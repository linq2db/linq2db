using System.Collections.Generic;
using System.Linq;

using LinqToDB;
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

		[ActiveIssue(6226, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}3{1}but was",
			Details = "Distinct().Count() over a client-method projection counts SELECT DISTINCT 1 and returns 1; measured on SQLite and SQL Server 2022.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6226")]
		public void DistinctCountWithClientMethodProjection(
			// SQLite and SQL Server 2022: a client-method projection under Distinct() becomes SELECT DISTINCT 1; both reported affected, no control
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

		[ActiveIssue(6250, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}7{1}but was",
			Details = "Distinct() over a client-computed value deduplicates on the input column and returns 17 rows; measured on every local provider.")]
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

		[ActiveIssue(6250, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}7{1}but was",
			Details = "Distinct().Count() over a client-constructed value with custom Equals counts input rows and returns 17; measured on every local provider.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6250")]
		public void DistinctCountOverClientSideConstructedValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Child
				.Select(c => new DistinctLastDigitHolder(c.ChildID))
				.Distinct()
				.Count();

			var result = db.Child
				.Select(c => new DistinctLastDigitHolder(c.ChildID))
				.Distinct()
				.Count();

			result.ShouldBe(expected);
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
					.Count(x => x.ChildID > 20) > 1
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
		[ActiveIssue(6175, Configuration = TestProvName.AllOracle12, ErrorMessage = "Expected: property Count equal to 3")]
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
					.Count() > 1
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

		// A SQL DISTINCT has no column for a client-side value, so the sub-query is refused and the
		// eager-load fallback takes over.
		[ActiveIssue(5787, ErrorMessage = "There is no method 'AggregateExecute'")]
		[ActiveIssue(5787, Configuration = TestProvName.AllYdb, SkipForLinqService = true, ErrorMessage = "Transaction is broken")]
		[Test]
		public void DistinctCountOfClientOnlyValueInCorrelatedSubquery([DataSources] string context)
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
						.Select(g => new { V = LastDigit(g.GrandChildID) })
						.Distinct()
						.Count(),
					Scalar = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => LastDigit(g.GrandChildID))
						.Distinct()
						.Count(),
				};

			AssertQuery(query);
		}

		[ActiveIssue(5787, ErrorMessage = "There is no method 'AggregateExecute'")]
		[ActiveIssue(5787, Configuration = TestProvName.AllYdb, SkipForLinqService = true, ErrorMessage = "Transaction is broken")]
		[Test]
		public void DistinctCountOfClientOnlyValueInGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.GrandChild
				group g by g.ParentID into grp
				orderby grp.Key
				select new
				{
					grp.Key,
					Cnt = grp
						.Select(x => new { V = LastDigit(x.GrandChildID) })
						.Distinct()
						.Count(),
				};

			AssertQuery(query);
		}

		[Test]
		public void DistinctCountOfClientOnlyValueRefuses([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(
				() => db.Child
					.Select(c => new { V = LastDigit(c.ChildID) })
					.Distinct()
					.Count(),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL.").IgnoreCase);

			Assert.That(
				() => db.Child
					.Select(c => LastDigit(c.ChildID))
					.Distinct()
					.Count(),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL.").IgnoreCase);

			Assert.That(
				() => db.Child
					.Select(c => LastDigit(c.ChildID))
					.Distinct()
					.Take(100)
					.Count(),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL.").IgnoreCase);
		}

		[Test]
		public void DistinctOfClientOnlyValueMaterializes([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
				.Distinct();

			AssertQuery(query);
		}

		[Test]
		public void DistinctCountOfMemberAndItsClientValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
				.Distinct();

			var expected = Child
				.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
				.Distinct()
				.ToList();

			query
				.Count()
				.ShouldBe(expected.Count);

			query
				.Where(x => x.ChildID > 20)
				.Count()
				.ShouldBe(expected.Count(x => x.ChildID > 20));

			query
				.Max(x => x.ChildID)
				.ShouldBe(expected.Max(x => x.ChildID));
		}

		[Test]
		public void DistinctCountOfMemberAndItsClientValueBelowWrapper([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Child
				.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
				.Distinct()
				.Count();

			db.Child
				.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
				.OrderBy(x => x.ChildID)
				.Distinct()
				.Count()
				.ShouldBe(expected);

			db.Child
				.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
				.Take(100)
				.Distinct()
				.Count()
				.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountOfMemberAndItsClientValueInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Count = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
						.Distinct()
						.Count(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountOfMemberAndItsClientValueInGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				orderby g.Key
				select new
				{
					g.Key,
					Count = g
						.Select(x => new { x.ChildID, Name = Label(x.ChildID) })
						.Distinct()
						.Count(),
				};

			AssertQuery(query);
		}

		static string Label(int first, int second) => first + "#" + second;

		[Test]
		public void DistinctCountOfClientValueOverOtherColumnRefuses([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Distinct()
					.Count(),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Label(").IgnoreCase);

			Assert.That(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Distinct()
					.Sum(x => x.ParentID),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Label(").IgnoreCase);

			Assert.That(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ParentID, c.ChildID) })
					.Distinct()
					.Count(),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Label(").IgnoreCase);

			Assert.That(
				() => db.Parent
					.Select(p => new { p.Value1, Kids = p.Children.Select(c => c.ChildID).ToList() })
					.Distinct()
					.Count(),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Children").IgnoreCase);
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
	}
}
