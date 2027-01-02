using System;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;

using LinqToDB;
using LinqToDB.Common;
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
	public class JoinOptimizeTests : TestBase
	{
		[Test]
		public void InnerJoinToSelf([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var dd = GetNorthwindAsList(context);

			var q = from od in db.OrderDetail
					join o1 in db.Order on od.OrderID equals o1.OrderID
					join o2 in db.Order on o1.OrderID equals o2.OrderID
					join o3 in db.Order on new {o1.OrderID, ID2 = o2.OrderID} equals new {o3.OrderID, ID2 = o3.OrderID}
					join od1 in db.OrderDetail on new {o1.OrderID, od.ProductID} equals new {od1.OrderID, od1.ProductID}
					join od2 in db.OrderDetail on new {od1.OrderID, od.ProductID} equals new {od2.OrderID, od2.ProductID}
					join od3 in db.OrderDetail on new {od1.OrderID, od2.ProductID} equals new {od3.OrderID, od3.ProductID}
					orderby od.OrderID, od.ProductID
					select new
					{
						OrderID = od.OrderID,
						ProductID = od.ProductID,
						OrderID1 = od3.OrderID,
						OrderID2 = od2.OrderID,
					};

			var q2 = from od in dd.OrderDetail
					 join o1 in dd.Order on od.OrderID equals o1.OrderID
					 join o2 in dd.Order on o1.OrderID equals o2.OrderID
					 join o3 in dd.Order on new {o1.OrderID, ID2 = o2.OrderID} equals new {o3.OrderID, ID2 = o3.OrderID}
					 join od1 in dd.OrderDetail on new {o1.OrderID, od.ProductID} equals new {od1.OrderID, od1.ProductID}
					 join od2 in dd.OrderDetail on new {od1.OrderID, od.ProductID} equals new {od2.OrderID, od2.ProductID}
					 join od3 in dd.OrderDetail on new {od1.OrderID, od2.ProductID} equals new {od3.OrderID, od3.ProductID}
					 orderby od.OrderID, od.ProductID
					 select new
					 {
						 OrderID = od.OrderID,
						 ProductID = od.ProductID,
						 OrderID1 = od3.OrderID,
						 OrderID2 = od2.OrderID,
					 };

			Assert.That(q2, Is.EqualTo(q));

			var ts = q.GetTableSource();
			Assert.That(ts.Joins, Has.Count.EqualTo(1));
		}
		[Test]
		public void InnerJoin([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var dd = GetNorthwindAsList(context);

			var q = from od in db.OrderDetail
					join o1 in db.Order on od.OrderID equals o1.OrderID
					join o2 in db.Order on new {od.OrderID, od.ProductID} equals new {OrderID = o2.OrderID, ProductID = 1}
					join o3 in db.Order on od.OrderID equals o3.OrderID
					join od2 in db.OrderDetail on new {od.OrderID, od.ProductID} equals new {od2.OrderID, od2.ProductID}
					join od3 in db.OrderDetail on new {od2.OrderID, od2.ProductID} equals new {od3.OrderID, od3.ProductID}
					select new
					{
						OrderID = od.OrderID,
						OrderDate = o3.OrderDate,
						ProductID = od3.ProductID,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
						OrderID3 = o3.OrderID,
					};

			var q2 = from od in dd.OrderDetail
					 join o1 in dd.Order on od.OrderID equals o1.OrderID
					 join o2 in dd.Order on new {od.OrderID, od.ProductID} equals new {OrderID = o2.OrderID, ProductID = 1}
					 join o3 in dd.Order on od.OrderID equals o3.OrderID
					 join od2 in dd.OrderDetail on new {od.OrderID, od.ProductID} equals new {od2.OrderID, od2.ProductID}
					 join od3 in dd.OrderDetail on new {od2.OrderID, od2.ProductID} equals new {od3.OrderID, od3.ProductID}
					 select new
					 {
						 OrderID = od.OrderID,
						 OrderDate = o3.OrderDate,
						 ProductID = od3.ProductID,
						 OrderID1 = o1.OrderID,
						 OrderID2 = o2.OrderID,
						 OrderID3 = o3.OrderID,
					 };
			using (Assert.EnterMultipleScope())
			{
				Assert.That(q2, Is.EqualTo(q));

				Assert.That(q.GetTableSource().Joins, Has.Count.EqualTo(1));
			}

			var proj1 = q.Select(v => v.OrderID);
			proj1.ToArray();
			var sq1 = proj1.GetSelectQuery();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(sq1.GetTableSource().Joins, Has.Count.EqualTo(1));
				Assert.That(sq1.GetWhere().Predicates, Is.Empty);
			}

			var proj2 = q.Select(v => v.OrderDate);
			proj2.ToArray();
			var sq2 = proj2.GetSelectQuery();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(sq2.GetTableSource().Joins, Has.Count.EqualTo(1));
				Assert.That(sq2.GetWhere().Predicates, Is.Empty);
			}
		}

		[Test]
		public void InnerJoinFalse([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var dd = GetNorthwindAsList(context);

			var q = from od in db.OrderDetail
					join o1 in db.Order on od.OrderID equals o1.OrderID
					join od1 in db.OrderDetail on new { o1.OrderID, od.ProductID } equals new { od1.OrderID, od1.ProductID }
					join od2 in db.OrderDetail on new { od.OrderID, od.ProductID } equals new { od2.OrderID, od2.ProductID }
					orderby o1.OrderID, od.ProductID
					select new
					{
						OrderID = od.OrderID,
						ProductID = od.ProductID,
						OrderID1 = o1.OrderID,
						OrderID2 = od2.OrderID,
					};

			var q2 = from od in dd.OrderDetail
					 join o1 in dd.Order on od.OrderID equals o1.OrderID
					 join od1 in dd.OrderDetail on new { o1.OrderID, od.ProductID } equals new { od1.OrderID, od1.ProductID }
					 join od2 in dd.OrderDetail on new { o1.OrderID, od.ProductID } equals new { od2.OrderID, od2.ProductID }
					 orderby o1.OrderID, od.ProductID
					 select new
					 {
						 OrderID = od.OrderID,
						 ProductID = od.ProductID,
						 OrderID1 = o1.OrderID,
						 OrderID2 = od2.OrderID,
					 };

			Assert.That(q2, Is.EqualTo(q));

			var ts = q.GetTableSource();
			Assert.That(ts.Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void LeftJoin([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					join o1 in db.Order on new {od.OrderID, od.ProductID} equals new {o1.OrderID, ProductID = 39}
					join e1 in db.Employee on o1.EmployeeID equals e1.EmployeeID
					from o2 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o3 in db.Order.Where(o => o.OrderID == od.OrderID && od.ProductID == 1).DefaultIfEmpty()
					from o4 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o5 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o6 in db.Order.Where(o => o.OrderID == od.OrderID && od.ProductID == 1).DefaultIfEmpty()
					from o7 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					join o8 in db.Order on od.OrderID equals o8.OrderID
					join e2 in db.Employee on o8.EmployeeID equals e2.EmployeeID
					from o9 in db.OrderDetail.Where(d => d.OrderID == od.OrderID && d.ProductID == od.ProductID).DefaultIfEmpty()
					from o10 in db.OrderDetail.Where(d => d.OrderID == od.OrderID && d.ProductID == od.ProductID).DefaultIfEmpty()
					where o5 != null && o5.OrderID > 1000
					orderby od.OrderID
					select new
					{
						OrderID = od.OrderID,
						OrderID1 = o1 == null ? 0 : o1.OrderID,
						OrderID2 = o2 == null ? 0 : o2.OrderID,
						OrderID3 = o3 == null ? 0 : o3.OrderID,
						OrderID4 = o4 == null ? 0 : o4.OrderID,
					};

			AssertQuery(q);

			var ts = q.GetTableSource();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ts.Joins.Count(j => j.JoinType == JoinType.Inner), Is.EqualTo(2));
				Assert.That(ts.Joins.Count(j => j.JoinType == JoinType.Left), Is.EqualTo(3));
			}
		}

		[Test]
		public void InnerJoin1([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					join o1 in db.Order on od.OrderID equals o1.OrderID
					join o2 in db.Order on od.OrderID equals o2.OrderID
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
					};

			Assert.That(q.GetTableSource().Joins, Has.Count.EqualTo(1));

			var proj1 = q.Select(v => v.OrderID);
			Assert.That(proj1.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void InnerJoinSubquery([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q1 = from od in db.OrderDetail
					 join o1 in db.Order on od.OrderID equals o1.OrderID
					 join o2 in db.Order on od.OrderID equals o2.OrderID
					 orderby od.OrderID
					 select new
					 {
						 od.OrderID,
						 o1.OrderDate,
						 OrderID1 = o1.OrderID,
						 OrderID2 = o2.OrderID,
					 };

			var q2 = from e in q1.Take(10)
					 join o1 in db.Order on e.OrderID equals o1.OrderID
					 select e;

			q2.ToArray();
			var ts = q2.GetTableSource();
			Assert.That(ts.Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void InnerJoinMixKeys([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					join o1 in db.Order on od.OrderID equals o1.OrderID
					join o2 in db.Order on o1.OrderID equals o2.OrderID
					join o3 in db.Order on o2.OrderID equals o3.OrderID
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
						OrderID3 = o3.OrderID,
					};

			q.ToArray();

			Assert.That(q.GetTableSource().Joins, Has.Count.EqualTo(1));

			var proj1 = q.Select(v => v.OrderID);
			proj1.ToArray();
			Assert.That(proj1.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void InnerAndLeftMixed([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					join o1 in db.Order on od.OrderID equals o1.OrderID
					from o2 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o3 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					join o4 in db.Order on o1.OrderID equals o4.OrderID
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
						OrderID3 = o3.OrderID,
						OrderID4 = o4.OrderID,
					};

			q.ToArray();
			Assert.That(q.GetTableSource().Joins, Has.Count.EqualTo(1));

			var proj1 = q.Select(v => v.OrderID);
			proj1.ToArray();
			Assert.That(proj1.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void InnerJoin2([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					join o1 in db.Order on new { od.OrderID, od.ProductID} equals new { o1.OrderID, ProductID = 100 }
					join o2 in db.Order on od.OrderID equals o2.OrderID
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
					};

			var sql = q.GetSelectQuery();
			Assert.That(sql.GetTableSource().Joins, Has.Count.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(sql.GetTableSource().Joins.First().Condition.Predicates, Has.Count.EqualTo(2));
				Assert.That(sql.GetWhere().Predicates, Is.Empty);
			}

			var proj1 = q.Select(v => v.OrderID);
			var sql1 = proj1.GetSelectQuery();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(sql1.GetTableSource().Joins, Has.Count.EqualTo(1));
				Assert.That(sql1.GetWhere().Predicates, Is.Empty);
			}
		}

		[Test]
		public void InnerJoin3([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					join o1 in db.Order on od.OrderID equals o1.OrderID
					join o2 in db.Order on od.OrderID equals o2.OrderID
					join o3 in db.Order on od.OrderID equals o3.OrderID
					where o1.OrderDate == TestData.DateTime || (o2.OrderDate < TestData.DateTime && o3.EmployeeID != null)
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
						OrderID3 = o3.OrderID,
					};

			Assert.That(q.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void LeftJoin1([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					from o1 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o2 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
					};

			var ts = q.GetTableSource();
			Assert.That(ts.Joins.Count(j => j.JoinType == JoinType.Left), Is.EqualTo(1));
		}

		[Test]
		public void LeftJoin2([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					from o1 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o2 in db.Order.Where(o => o.OrderID == od.OrderID && od.ProductID == 100).DefaultIfEmpty()
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
					};

			var ts = q.GetTableSource();
			Assert.That(ts.Joins.Count(j => j.JoinType == JoinType.Left), Is.EqualTo(2));
		}

		[Test]
		public void LeftJoinProjection([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q = from od in db.OrderDetail
					from o1 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o2 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					orderby od.OrderID
					select new
					{
						od.OrderID,
						o1.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
					};

			Assert.That(q.GetTableSource().Joins, Has.Count.EqualTo(1), "Join not optimized");

			var qw = q.Where(v => v.OrderDate != null);
			Assert.That(qw.GetTableSource().Joins, Has.Count.EqualTo(2), "If LEFT join is used in where condition - it can not be optimized");

			var proj1 = q.Select(v => v.OrderID1);
			Assert.That(proj1.GetTableSource().Joins, Has.Count.EqualTo(1));

			var proj2 = qw.Select(v => v.OrderID1);
			Assert.That(proj2.GetTableSource().Joins, Has.Count.EqualTo(1));

			var proj3 = q.Select(v => v.OrderID);
			Assert.That(proj3.GetTableSource().Joins, Is.Empty, "All joins should be optimized");
		}

		[Test]
		public void LeftJoinProjectionSubquery([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q1 = from od in db.OrderDetail
					 from o1 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					 from o2 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					 orderby od.OrderID
					 select new
					 {
						 od.OrderID,
						 o1.OrderDate,
						 OrderID1 = o1.OrderID,
						 OrderID2 = o2.OrderID,
					 };

			var q = from od in q1.Take(10)
					from o1 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					from o2 in db.Order.Where(o => o.OrderID == od.OrderID).DefaultIfEmpty()
					orderby od.OrderID
					select new
					{
						od.OrderID,
						od.OrderDate,
						OrderID1 = o1.OrderID,
						OrderID2 = o2.OrderID,
					};

			q.ToArray();

			Assert.That(q.GetTableSource().Joins, Has.Count.EqualTo(1), "Join not optimized");

			var ts = q.GetTableSource();
			Assert.That(ts.Joins, Has.Count.EqualTo(1), "Join should be optimized");

#pragma warning disable CS0472 // comparison of int with null
			var qw = q.Where(v => v.OrderID1 != null);
#pragma warning restore CS0472
			qw.ToArray();
			Assert.That(qw.GetTableSource().Joins, Has.Count.EqualTo(2), "If LEFT join is used in where condition - it can not be optimized");

			var proj1 = q.Select(v => v.OrderID1);
			Assert.That(proj1.GetTableSource().Joins, Has.Count.EqualTo(1));

			var proj2 = qw.Select(v => v.OrderID1);
			Assert.That(proj2.GetTableSource().Joins, Has.Count.EqualTo(1));

			var proj3 = q.Select(v => v.OrderID);
			Assert.That(proj3.GetTableSource().Joins, Is.Empty, "All joins should be optimized");
		}

		[Test]
		public void SelftJoinFail([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q1 = from od in db.Order
					 join od2 in db.Order on od.EmployeeID equals od2.OrderID
					 select od;

			Assert.That(q1.GetTableSource().Joins, Has.Count.EqualTo(1));

			var q2 = from od in db.Order
					 join od2 in db.Order on od.OrderID equals od2.EmployeeID
					 select od;

			Assert.That(q2.GetTableSource().Joins, Has.Count.EqualTo(1));

			var q3 = from od in db.Order
					 join od2 in db.Order on new {ID1 = od.OrderID, ID2 = od.EmployeeID!.Value} equals new {ID1 = od2.EmployeeID!.Value, ID2 = od2.OrderID}
					 select od;

			Assert.That(q3.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void SelftJoinOptimized([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q1 = from od in db.Order
					 join od2 in db.Order on od.OrderID equals od2.OrderID
					 select od;

			Assert.That(q1.GetTableSource().Joins, Is.Empty);

			var q2 = from od in db.Order
					 join od2 in db.Order on new {od.OrderID, od.EmployeeID} equals new {od2.OrderID, od2.EmployeeID}
					 select od;

			Assert.That(q2.GetTableSource().Joins, Is.Empty);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void SelfJoinOnKeyAndNullableColumnKeepsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var joined =
				from l in db.Person
				join r in db.Person on new { l.ID, l.MiddleName } equals new { r.ID, r.MiddleName }
				select new { l.ID, r.MiddleName };

			AssertQuery(joined);

			joined
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);

			var filtered =
				from l in db.Person
				from r in db.Person.Where(r => r.ID == l.ID && r.MiddleName == l.MiddleName)
				select new { l.ID, r.MiddleName };

			AssertQuery(filtered);

			filtered
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void SelfJoinOnNullableKeyMemberKeepsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Parent
				join r in db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 })
					on new { l.ParentID, l.Value1 } equals new { r.ParentID, r.Value1 }
				select new { l.ParentID, r.Value1 };

			var expected =
				from p in Parent
				select new { p.ParentID, p.Value1 };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void SelfJoinOnNullableKeyWithSqlComparisonDropsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			// The comparison itself drops the NULL rows here, so the removed join has to leave a filter behind.
			var query =
				from l in db.Person
				join r in db.Person.HasUniqueKey(p => p.MiddleName) on l.MiddleName equals r.MiddleName
				select new { l.ID, r.MiddleName };

			var expected =
				from l in Person
				join r in Person on l.MiddleName equals r.MiddleName
				select new { l.ID, r.MiddleName };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void SelfJoinOnNullableKeyMemberWithNotNullCheckDropsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			// The null check is folded into the comparison before the join is removed.
			var query =
				from l in db.Parent
				from r in db.Parent
					.HasUniqueKey(p => new { p.ParentID, p.Value1 })
					.InnerJoin(r => r.ParentID == l.ParentID && r.Value1 == l.Value1 && r.Value1 != null)
				select new { l.ParentID, r.Value1 };

			var expected =
				from p in Parent
				where p.Value1 != null
				select new { p.ParentID, p.Value1 };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void SelfJoinOnNullableKeyMemberUnderLikeSqlDropsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(
				context,
				o => o
					.UseOptimizeJoins(optimizeJoins)
					.UseCompareNulls(CompareNulls.LikeSql));

			var query =
				from l in db.Parent
				join r in db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 })
					on new { l.ParentID, l.Value1 } equals new { r.ParentID, r.Value1 }
				select new { l.ParentID, r.Value1 };

			var expected =
				from p in Parent
				where p.Value1 != null
				select new { p.ParentID, p.Value1 };

			// LikeSql deviates from LINQ to Objects on purpose, so AssertQuery would expect the NULL rows
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn,
			AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		public void LeftSelfJoinReadByAnotherJoinKeepsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Person
				from r in db.Person.LeftJoin(r => r.ID == l.ID && r.MiddleName == l.MiddleName)
				from p in db.Patient.LeftJoin(p => p.PersonID == r.ID)
				select new { l.ID, Diagnosis = (string?)p.Diagnosis };

			AssertQuery(query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 1 : 2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void LeftSelfJoinUnderLikeSqlReadByAnotherJoinKeepsUnmatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(
				context,
				o => o
					.UseOptimizeJoins(optimizeJoins)
					.UseCompareNulls(CompareNulls.LikeSql));

			// A person without a middle name has no match here but stays in the result. A filter cannot replace such a join,
			// so the join is kept.
			var query =
				from l in db.Person
				from r in db.Person.LeftJoin(r => r.ID == l.ID && r.MiddleName == l.MiddleName)
				from p in db.Patient.LeftJoin(p => p.PersonID == r.ID)
				select new { l.ID, Diagnosis = (string?)p.Diagnosis };

			var expected =
				from l in Person
				select new
				{
					l.ID,
					Diagnosis = Patient
						.Where(p => l.MiddleName != null && p.PersonID == l.ID)
						.Select(p => p.Diagnosis)
						.FirstOrDefault(),
				};

			// LikeSql deviates from LINQ to Objects on purpose, so AssertQuery would expect the diagnosis of every person
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		public void SelfJoinBeforeRightJoinKeepsUnmatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Person
				from r in db.Person.InnerJoin(r => r.ID == l.ID)
				from p in db.Parent.RightJoin(p => p.ParentID == r.ID)
				select new { ID = (int?)l.ID, p.ParentID };

			var expected =
				from p in Parent
				select new
				{
					ID = Person
						.Where(l => l.ID == p.ParentID)
						.Select(l => (int?)l.ID)
						.FirstOrDefault(),
					p.ParentID,
				};

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 1 : 2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		public void SelfJoinAfterRightJoinDropsUnmatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			// The RIGHT JOIN adds rows without a person. The self-join drops them, so the removed join has to leave a filter on the key.
			var query =
				from l in db.Person
				from p in db.Parent.RightJoin(p => p.ParentID == l.ID)
				from r in db.Person.InnerJoin(r => r.ID == l.ID && r.MiddleName == l.MiddleName)
				select new { r.ID, p.ParentID };

			var expected =
				from l in Person
				join p in Parent on l.ID equals p.ParentID
				select new { l.ID, p.ParentID };

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 1 : 2);
		}

		// Native Access, SqlCe, MySQL and Sybase have no FULL JOIN.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void SelfJoinOnNullableKeyAfterFullJoinDropsUnmatchedRows(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllMySql, TestProvName.AllSybase)] string context,
			[Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			// The FULL JOIN adds rows whose whole left side is NULL. A null-safe comparison accepts them as the left operand,
			// but no row of the second table has a NULL key, so the join drops them.
			var query =
				from l in db.GrandChild
				from p in db.Parent.FullJoin(p => p.ParentID == l.ParentID)
				from r in db.GrandChild
					.HasUniqueKey(g => g.GrandChildID)
					.InnerJoin(r => r.GrandChildID == l.GrandChildID)
				select new { ParentID = (int?)p.ParentID, r.GrandChildID };

			var expected =
				from g in GrandChild
				select new { g.ParentID, g.GrandChildID };

			// AssertQuery cannot run FullJoin and HasUniqueKey in memory
			AreEqual(expected, query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void SqlSelfJoinAfterNullSafeSelfJoinDropsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinNullKey", Parent.Where(p => p.ParentID <= 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			// A row the RIGHT JOIN adds has an empty left side. The first self-join is null-safe and pairs it with the NULL key,
			// the second one is a SQL comparison and drops it, so the first cannot stand for the second.
			var query =
				from l in table
				from p in db.Parent.RightJoin(p => p.ParentID == l.ParentID)
				from r1 in keyed.InnerJoin(r => r.Value1 == l.Value1)
				join r2 in keyed on l.Value1 equals r2.Value1
				select new { p.ParentID, r2.Value1 };

			var expected =
				from p in Parent
				where p.ParentID <= 3 && p.Value1 != null
				select new { p.ParentID, p.Value1 };

			// AssertQuery cannot run RightJoin and HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 2 : 3);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void EqualSelfJoinsAroundRightJoinDropUnmatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinNullKey", Parent.Where(p => p.ParentID == 1 || p.ParentID == 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			// The second RIGHT JOIN adds rows after the first self-join, so only the second self-join can drop them.
			var query =
				from l in table
				from p1 in db.Parent.RightJoin(p => p.ParentID == l.ParentID)
				from r1 in keyed.InnerJoin(r => r.Value1 == l.Value1)
				from p2 in db.Parent.RightJoin(p => p.ParentID == r1.ParentID)
				from r2 in keyed.InnerJoin(r => r.Value1 == l.Value1)
				select new { p2.ParentID, r2.Value1 };

			var expected =
				from p in Parent
				where p.ParentID == 1 || p.ParentID == 3
				select new { p.ParentID, p.Value1 };

			// AssertQuery cannot run RightJoin and HasUniqueKey in memory
			AreEqual(expected, query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void EqualJoinsAroundRightJoinDropUnmatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Parent
				from r1 in db.Person.InnerJoin(r => r.ID == l.ParentID)
				from c in db.Child.RightJoin(c => c.ParentID == r1.ID)
				from r2 in db.Person.InnerJoin(r => r.ID == l.ParentID)
				select new { c.ChildID, r2.ID };

			var expected =
				from c in Child
				join r in Person on c.ParentID equals r.ID
				select new { c.ChildID, r.ID };

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(3);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void EqualJoinsBeforeRightJoinAreMerged([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Parent
				from r1 in db.Person.InnerJoin(r => r.ID == l.ParentID)
				from r2 in db.Person.InnerJoin(r => r.ID == l.ParentID)
				from c in db.Child.RightJoin(c => c.ParentID == r2.ID)
				select new { c.ChildID, ID1 = (int?)r1.ID, ID2 = (int?)r2.ID };

			var expected =
				from c in Child
				join r in Person on c.ParentID equals r.ID into persons
				from r in persons.DefaultIfEmpty()
				select new { c.ChildID, ID1 = r?.ID, ID2 = r?.ID };

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 2 : 3);
		}

		// The rows the RIGHT JOIN adds have no first person, and the second LEFT JOIN finds none for them either.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "firstJoin", AlsoWhenValue = SqlJoinType.Inner)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "firstJoin", AlsoWhenValue = SqlJoinType.Inner)]
		public void EqualLeftJoinAfterRightJoinIsMerged([DataSources] string context, [Values(SqlJoinType.Inner, SqlJoinType.Left)] SqlJoinType firstJoin)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from a in db.Person.Join(firstJoin, a => a.ID == p.ParentID)
				from c in db.Child.RightJoin(c => c.ParentID == p.ParentID)
				from b in db.Person.LeftJoin(b => b.ID == p.ParentID)
				select new { c.ChildID, a.FirstName, b.LastName };

			var expected =
				from c in Child
				join a in Person on c.ParentID equals a.ID into persons
				from a in persons.DefaultIfEmpty()
				select new { c.ChildID, a?.FirstName, a?.LastName };

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected!, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);
		}

		// Only the first comparison rejects NULL. One is enough: the added rows have both left columns empty.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void EqualLeftJoinOnTwoColumnsAfterRightJoinIsMerged([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var keyed = db.Parent.HasUniqueKey(p => p.ParentID);

			var query =
				from g in db.GrandChild
				from a in keyed.LeftJoin(a => a.ParentID == g.ParentID && a.Value1 == g.ParentID)
				from c in db.Child.RightJoin(c => c.ChildID == g.ChildID)
				from b in keyed.LeftJoin(b => b.ParentID == g.ParentID && b.Value1 == g.ParentID)
				select new { c.ChildID, ID1 = (int?)a.ParentID, ID2 = (int?)b.ParentID };

			var expected =
				from c in Child
				join g in GrandChild on c.ChildID equals g.ChildID into grandChildren
				from g in grandChildren.DefaultIfEmpty()
				let id = g?.ParentID is 1 or 3 ? g.ParentID : null
				select new { c.ChildID, ID1 = id, ID2 = id };

			// AssertQuery cannot run RightJoin and HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);
		}

		// Native Access runs the same SQL but does not pair the added rows with the NULL key.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void NullSafeLeftJoinAfterRightJoinStaysApart([DataSources(TestProvName.AllNativeAccess)] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("LeftJoinNullKey", Parent.Where(p => p.ParentID <= 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			// The second join pairs the rows that the RIGHT JOIN adds with the NULL key, the first one has nothing there.
			var query =
				from g in db.GrandChild
				from a in keyed.LeftJoin(a => a.Value1 == g.ParentID)
				from c in db.Child.RightJoin(c => c.ChildID == g.ChildID)
				from b in keyed.LeftJoin(b => b.Value1 == g.ParentID)
				select new { c.ChildID, ID1 = (int?)a.ParentID, ID2 = (int?)b.ParentID };

			var expected =
				from c in Child
				join g in GrandChild on c.ChildID equals g.ChildID into grandChildren
				from g in grandChildren.DefaultIfEmpty()
				let id = g?.ParentID is 1 or 3 ? g.ParentID : null
				select new { c.ChildID, ID1 = id, ID2 = g == null ? 2 : id };

			// AssertQuery cannot run RightJoin and HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(3);
		}

		// Native Access runs the same SQL but does not pair the added rows with the NULL key.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void LeftSelfJoinAfterRightJoinKeepsMatchedNullKey([DataSources(TestProvName.AllNativeAccess)] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinNullKey", Parent.Where(p => p.ParentID <= 3));

			// The left side of a row the RIGHT JOIN adds is empty, but the null-safe LEFT JOIN pairs it with the NULL key,
			// so the joined table cannot be read from the left one.
			var query =
				from l in table
				from p in db.Parent.RightJoin(p => p.ParentID == l.ParentID)
				from r in table
					.HasUniqueKey(r => r.Value1)
					.LeftJoin(r => r.Value1 == l.Value1)
				from c in db.Parent.LeftJoin(c => c.ParentID == r.ParentID)
				select new { p.ParentID, MatchedID = (int?)c.ParentID };

			var nullKeyID = Parent.Single(p => p.ParentID <= 3 && p.Value1 == null).ParentID;

			var expected =
				from p in Parent
				select new { p.ParentID, MatchedID = (int?)(p.ParentID <= 3 ? p.ParentID : nullKeyID) };

			// AssertQuery cannot run RightJoin and HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(3);
		}

		// Informix pairs NULL keys in the SQL comparison too when a null-safe join on the same columns follows it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void SqlJoinIsNotReplacedByNullSafeJoin([DataSources(TestProvName.AllInformix)] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinNullKey", Parent.Where(p => p.ParentID <= 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			// A null-safe join pairs the NULL key, so it cannot stand for a SQL comparison. The other way round it can.
			var nullSafeFirst =
				from p in db.Parent
				from r1 in keyed.InnerJoin(r => r.Value1 == p.Value1)
				join r2 in keyed on p.Value1 equals r2.Value1
				select new { p.ParentID, ID1 = r1.ParentID, ID2 = r2.ParentID };

			var sqlFirst =
				from p in db.Parent
				join r1 in keyed on p.Value1 equals r1.Value1
				from r2 in keyed.InnerJoin(r => r.Value1 == p.Value1)
				select new { p.ParentID, ID1 = r1.ParentID, ID2 = r2.ParentID };

			var expected =
				from p in Parent
				from r in Parent
				where r.ParentID <= 3 && r.Value1 != null && r.Value1 == p.Value1
				select new { p.ParentID, ID1 = r.ParentID, ID2 = r.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, nullSafeFirst);
			AreEqual(expected, sqlFirst);

			nullSafeFirst
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);

			// YDB compares the null-safe key in WHERE, so both joins stay
			sqlFirst
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins && !context.IsAnyOf(TestProvName.AllYdb) ? 1 : 2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		public void MergedJoinKeepsComparisonRejectingNull([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinNullKey", Parent.Where(p => p.ParentID <= 3));

			var keyed = table
				.HasUniqueKey(p => p.ParentID)
				.HasUniqueKey(p => p.Value1);

			// The other key alone allows the merge, so the comparison that rejects NULL moves to the join that stays.
			var query =
				from p in db.Parent
				from r1 in keyed.InnerJoin(r => r.ParentID == p.ParentID && r.Value1 == p.Value1)
				from r2 in keyed.InnerJoin(r => r.ParentID == p.ParentID && r.Value1 == p.Value1 && r.Value1 != null)
				select new { p.ParentID, ID1 = r1.ParentID, ID2 = r2.ParentID };

			var expected =
				from p in Parent
				where p.ParentID <= 3 && p.Value1 != null
				select new { p.ParentID, ID1 = p.ParentID, ID2 = p.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 1 : 2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void SqlLeftJoinIsNotReplacedByNullSafeLeftJoin([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinNullKey", Parent.Where(p => p.ParentID <= 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			var query =
				from p in db.Parent
				from r1 in keyed.LeftJoin(r => r.Value1 == p.Value1)
				from r2 in keyed.LeftJoin(r => r.Value1 == p.Value1 && r.Value1 != null)
				select new { p.ParentID, ID1 = (int?)r1.ParentID, ID2 = (int?)r2.ParentID };

			var expected =
				from p in Parent
				let id = Parent
					.Where(r => r.ParentID <= 3 && r.Value1 == p.Value1)
					.Select(r => (int?)r.ParentID)
					.FirstOrDefault()
				select new { p.ParentID, ID1 = id, ID2 = p.Value1 == null ? null : id };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);
		}

		// Only the null-safe join finds the row with the NULL key, so the join that rejects NULL cannot stand for it.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void EqualLeftJoinsWithSqlComparisonFirstStayApart([DataSources] string context, [Values] bool optimizeJoins)
		{
			KeyedNullableRow[] rows = [new() { Id = 1, A = 1, B = 1 }, new() { Id = 2, A = 2, B = null }, new() { Id = 3, A = 3, B = 1 }];

			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var t  = db.CreateLocalTable(rows);

			var keyed = db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 });

			var query =
				from r in t
				from b in keyed.LeftJoin(b => b.ParentID == r.A && b.Value1 == r.B && b.Value1 != null)
				from a in keyed.LeftJoin(a => a.ParentID == r.A && a.Value1 == r.B)
				select new { r.Id, A = (int?)a.ParentID, B = (int?)b.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(
				[
					new { Id = 1, A = (int?)1, B = (int?)1 },
					new { Id = 2, A = (int?)2, B = (int?)null },
					new { Id = 3, A = (int?)null, B = (int?)null },
				],
				query);
		}

		// The LEFT JOIN rejects NULL and the INNER JOIN accepts it, so the merged join would lose the match on the NULL key.
		[Test]
		public void NullSafeInnerJoinAfterSqlLeftJoinKeepsNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			KeyedNullableRow[] rows = [new() { Id = 1, A = 1, B = 1 }, new() { Id = 2, A = 2, B = null }, new() { Id = 3, A = 3, B = 1 }];

			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var t  = db.CreateLocalTable(rows);

			var keyed = db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 });

			var query =
				from r in t
				from a in keyed.LeftJoin(a => a.ParentID == r.A && a.Value1 == r.B && a.Value1 != null)
				from b in keyed.InnerJoin(b => b.ParentID == r.A && b.Value1 == r.B)
				select new { r.Id, A = (int?)a.ParentID, B = b.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(
				[
					new { Id = 1, A = (int?)1, B = 1 },
					new { Id = 2, A = (int?)null, B = 2 },
				],
				query);
		}

		// No row with NULL is left after the INNER JOIN, so it can stand for a LEFT JOIN that accepts NULL.
		[Test]
		public void NullSafeLeftJoinAfterSqlInnerJoinIsMerged([DataSources] string context)
		{
			KeyedNullableRow[] rows = [new() { Id = 1, A = 1, B = 1 }, new() { Id = 2, A = 2, B = null }, new() { Id = 3, A = 3, B = 1 }];

			using var db = GetDataContext(context, o => o.UseOptimizeJoins(true));
			using var t  = db.CreateLocalTable(rows);

			var keyed = db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 });

			var query =
				from r in t
				from a in keyed.InnerJoin(a => a.ParentID == r.A && a.Value1 == r.B && a.Value1 != null)
				from b in keyed.LeftJoin(b => b.ParentID == r.A && b.Value1 == r.B)
				select new { r.Id, A = a.ParentID, B = (int?)b.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual([new { Id = 1, A = 1, B = (int?)1 }], query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(1);
		}

		// Joins that treat NULL alike are still merged, also over a LEFT JOIN between them.
		[Test]
		public void EqualJoinsAroundLeftJoinAreMerged([DataSources] string context, [Values] bool leftJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(true));
			using var t  = db.CreateLocalTable<KeyedNullableRow>();

			var joinType = leftJoins ? SqlJoinType.Left : SqlJoinType.Inner;
			var keyed    = db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 });

			var query =
				from r in t
				from a in keyed.Join(joinType, a => a.ParentID == r.A && a.Value1 == r.B)
				from p in db.Person.LeftJoin(p => p.ID == r.Id)
				from b in keyed.Join(joinType, b => b.ParentID == r.A && b.Value1 == r.B)
				select new { r.Id, A = (int?)a.ParentID, p.FirstName, B = (int?)b.ParentID };

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);
		}

		[Test]
		public void InnerJoinAfterEqualLeftJoinDropsUnmatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from p in db.Parent
				from a in db.Person.LeftJoin(a => a.ID == p.Value1)
				from b in db.Person.InnerJoin(b => b.ID == p.Value1)
				select new { p.ParentID, a.FirstName, b.LastName };

			AssertQuery(query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 1 : 2);
		}

		[Test]
		public void InsertOverInnerJoinAfterEqualLeftJoinInsertsMatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var t  = db.CreateLocalTable<KeyedNullableRow>();

			var query =
				from p in db.Parent
				from a in db.Person.LeftJoin(a => a.ID == p.Value1)
				from b in db.Person.InnerJoin(b => b.ID == p.Value1)
				select new { p.ParentID, A = (int?)a.ID, B = b.ID };

			query.Insert(t, r => new KeyedNullableRow { Id = r.ParentID, A = r.A, B = r.B });

			var expected =
				from p in Parent
				join b in Person on p.Value1 equals b.ID
				select new { Id = p.ParentID, A = (int?)b.ID, B = (int?)b.ID };

			AreEqual(expected, t.Select(r => new { r.Id, r.A, r.B }));
		}

		// The INNER JOIN finds a match for every row, so only the comparison with NULL decides whether the LEFT JOIN may become INNER.
		[Test]
		public void NullSafeInnerJoinAfterSqlLeftJoinKeepsEveryRow([DataSources] string context, [Values] bool optimizeJoins)
		{
			KeyedNullableRow[] rows = [new() { Id = 1, A = 1, B = 1 }, new() { Id = 2, A = 2, B = null }];

			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var t  = db.CreateLocalTable(rows);

			var keyed = db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 });

			var query =
				from r in t
				from a in keyed.LeftJoin(a => a.ParentID == r.A && a.Value1 == r.B && a.Value1 != null)
				from b in keyed.InnerJoin(b => b.ParentID == r.A && b.Value1 == r.B)
				select new { r.Id, A = (int?)a.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(
				[
					new { Id = 1, A = (int?)1 },
					new { Id = 2, A = (int?)null },
				],
				query);
		}

		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void InnerJoinAfterEqualLeftSelfJoinDropsUnmatchedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Person
				join r in db.Person on l.ID equals r.ID
				from c in db.Parent.RightJoin(c => c.ParentID == l.ID)
				from a in db.Person.LeftJoin(a => a.ID == r.ID)
				from b in db.Person.InnerJoin(b => b.ID == r.ID)
				select new { c.ParentID, a.FirstName, b.LastName };

			var expected =
				from c in Parent
				join p in Person on c.ParentID equals p.ID
				select new { c.ParentID, p.FirstName, p.LastName };

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);
		}

		// The second join to Person reads Child, which is joined after the first one, so it cannot move there.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessJoinOnTwoTables)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessJoinOnTwoTables)]
		public void InnerJoinThatReadsLaterTableStaysApart([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from p in db.Parent
				from a in db.Person.InnerJoin(a => a.ID == p.Value1)
				from c in db.Child.InnerJoin(c => c.ParentID == p.ParentID)
				from b in db.Person.InnerJoin(b => b.ID == p.Value1 && b.ID * 10 + 1 != c.ChildID)
				select new { p.ParentID, a.FirstName, b.LastName, c.ChildID };

			AssertQuery(query);

			// for YDB the condition is in WHERE, so the second join can be removed
			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins && context.IsAnyOf(TestProvName.AllYdb) ? 2 : 3);
		}

		// The rest of the condition does not read Child, so it can move over that join.
		[Test]
		public void InnerJoinWithOtherConditionIsMergedOverOtherJoin([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(true));

			var query =
				from p in db.Parent
				from a in db.Person.InnerJoin(a => a.ID == p.Value1)
				from c in db.Child.InnerJoin(c => c.ParentID == p.ParentID)
				from b in db.Person.InnerJoin(b => b.ID == p.Value1 && b.ID != p.ParentID)
				select new { p.ParentID, a.FirstName, b.LastName, c.ChildID };

			AssertQuery(query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);
		}

		// `b.ID = p.ParentID` and `b.ID = c.ParentID` are one comparison, so `a.ID = p.Value1` has no pair.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessJoinOnTwoTables)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessJoinOnTwoTables)]
		public void EqualLeftJoinWithExtraComparisonStaysApart([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var leftThenLeft =
				from p in db.Parent
				from c in db.Child.InnerJoin(c => c.ParentID == p.ParentID)
				from a in db.Person.LeftJoin(a => a.ID == p.ParentID && a.ID == p.Value1)
				from b in db.Person.LeftJoin(b => b.ID == p.ParentID && b.ID == c.ParentID)
				select new { p.ParentID, c.ChildID, a.FirstName, b.LastName };

			AssertQuery(leftThenLeft);

			leftThenLeft
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(3);

			var leftThenInner =
				from p in db.Parent
				from c in db.Child.InnerJoin(c => c.ParentID == p.ParentID)
				from a in db.Person.LeftJoin(a => a.ID == p.ParentID && a.ID == p.Value1)
				from b in db.Person.InnerJoin(b => b.ID == p.ParentID && b.ID == c.ParentID)
				select new { p.ParentID, c.ChildID, a.FirstName, b.LastName };

			AssertQuery(leftThenInner);

			leftThenInner
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(3);
		}

		// The first join is INNER, so it has already dropped the rows that fail its extra comparison.
		[Test]
		public void EqualLeftJoinIsMergedIntoInnerJoinWithExtraComparison([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(true));

			var query =
				from p in db.Parent
				from c in db.Child.InnerJoin(c => c.ParentID == p.ParentID)
				from a in db.Person.InnerJoin(a => a.ID == p.ParentID && a.ID == p.Value1)
				from b in db.Person.LeftJoin(b => b.ID == p.ParentID && b.ID == c.ParentID)
				select new { p.ParentID, c.ChildID, a.FirstName, b.LastName };

			AssertQuery(query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(2);
		}

		// The LEFT JOIN compares one more column and finds no person for the second parent, while the INNER JOIN finds one.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessJoinOnTwoTables)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessJoinOnTwoTables)]
		public void InnerJoinAfterStricterLeftJoinKeepsItsRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from p in db.Parent
				from c in db.Child.InnerJoin(c => c.ParentID == p.ParentID)
				from a in db.Person.LeftJoin(a => a.ID == p.ParentID && a.ID == p.Value1)
				from b in db.Person.InnerJoin(b => b.ID == p.ParentID && b.ID == c.ParentID)
				where p.ParentID <= 3
				select new { p.ParentID, c.ChildID, a.FirstName };

			AssertQuery(query);
		}

		// The join that becomes INNER must not take in a join that reads a later table.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessJoinOnTwoTables)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessJoinOnTwoTables)]
		public void InnerJoinThatReadsLaterTableStaysApartFromMergedLeftJoin([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from p in db.Parent
				from a in db.Person.LeftJoin(a => a.ID == p.Value1)
				from b in db.Person.InnerJoin(b => b.ID == p.Value1)
				from c in db.Child.InnerJoin(c => c.ParentID == p.ParentID)
				from d in db.Person.InnerJoin(d => d.ID == p.Value1 && d.ID * 10 + 1 != c.ChildID)
				select new { p.ParentID, a.FirstName, b.LastName, d.Gender, c.ChildID };

			AssertQuery(query);

			// for YDB the condition is in WHERE, so the last join can be removed too
			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(!optimizeJoins ? 4 : context.IsAnyOf(TestProvName.AllYdb) ? 2 : 3);
		}

		// The filter that replaces the removed join would run after the RIGHT JOIN and drop the rows it adds.
		// Native Access rejects the RIGHT JOIN over the kept self-join ("JOIN expression not supported")
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void SelfJoinOnNullableKeyBeforeRightJoinKeepsItsRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Person
				join r in db.Person.HasUniqueKey(p => p.MiddleName) on l.MiddleName equals r.MiddleName
				from p in db.Parent.RightJoin(p => p.ParentID == r.ID)
				select new { ID = (int?)l.ID, p.ParentID };

			var expected =
				from p in Parent
				select new
				{
					ID = Person
						.Where(l => l.ID == p.ParentID && l.MiddleName != null)
						.Select(l => (int?)l.ID)
						.FirstOrDefault(),
					p.ParentID,
				};

			// AssertQuery cannot run RightJoin and HasUniqueKey in memory
			AreEqual(expected, query);
		}

		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void SelfJoinWithOtherConditionBeforeRightJoinKeepsItsRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Person
				from r in db.Person.InnerJoin(r => r.ID == l.ID && (l.FirstName == "John" || r.LastName == "Doe"))
				from p in db.Parent.RightJoin(p => p.ParentID == r.ID)
				select new { ID = (int?)l.ID, p.ParentID };

			var expected =
				from p in Parent
				select new
				{
					ID = Person
						.Where(l => l.ID == p.ParentID && (l.FirstName == "John" || l.LastName == "Doe"))
						.Select(l => (int?)l.ID)
						.FirstOrDefault(),
					p.ParentID,
				};

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);
		}

		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void SelfJoinOnNullableColumnUnderLikeSqlBeforeRightJoinKeepsItsRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(
				context,
				o => o
					.UseOptimizeJoins(optimizeJoins)
					.UseCompareNulls(CompareNulls.LikeSql));

			var query =
				from l in db.Person
				join r in db.Person on new { l.ID, l.MiddleName } equals new { r.ID, r.MiddleName }
				from p in db.Parent.RightJoin(p => p.ParentID == r.ID)
				select new { ID = (int?)l.ID, p.ParentID };

			var expected =
				from p in Parent
				select new
				{
					ID = Person
						.Where(l => l.ID == p.ParentID && l.MiddleName != null)
						.Select(l => (int?)l.ID)
						.FirstOrDefault(),
					p.ParentID,
				};

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);
		}

		// The second person is merged into the first, and the comparison that reads it has to see that the first can be
		// NULL after the RIGHT JOIN.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void EqualJoinsOnMergedSourceKeepStricterNullComparison([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("MergedSourceNullKey", Parent.Where(p => p.ParentID <= 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			var query =
				from p in db.Parent
				from a in db.Person.InnerJoin(a => a.ID == p.ParentID)
				from b in db.Person.InnerJoin(b => b.ID == p.ParentID)
				from c in db.Parent.RightJoin(c => c.ParentID == a.ID)
				from r1 in keyed.InnerJoin(r => r.Value1 == b.ID)
				from r2 in keyed.InnerJoin(r => r.Value1 == a.ID && r.Value1 != null)
				select new { c.ParentID, ID1 = r1.ParentID, ID2 = r2.ParentID };

			var expected =
				from c in Parent
				join a in Person on c.ParentID equals a.ID
				join r in Parent.Where(r => r.ParentID <= 3) on a.ID equals r.Value1
				select new { c.ParentID, ID1 = r.ParentID, ID2 = r.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);
		}

		// The second person is merged into the first. The join on the main table's own key reads it, and has to see that the
		// first can be NULL after the RIGHT JOIN: the rows that join adds match the parent with NULL.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void SelfJoinThroughMergedSourceKeepsNullKey([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("MergedSourceSelfJoin", Parent.Where(p => p.ParentID <= 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			var query =
				from l in keyed
				from a in db.Person.InnerJoin(a => a.ID == l.Value1)
				from b in db.Person.InnerJoin(b => b.ID == l.Value1)
				from p in db.Parent.RightJoin(p => p.ParentID == l.ParentID)
				from r in keyed.InnerJoin(r => r.Value1 == b.ID)
				select new { p.ParentID, a.FirstName, ID = r.ParentID };

			var expected =
				from p in Parent
				let a = Person.FirstOrDefault(a => p.ParentID <= 3 && a.ID == p.Value1)
				select new { p.ParentID, FirstName = a?.FirstName!, ID = a == null ? 2 : p.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);
		}

		// The self-join is merged into the main table, so the condition of the first equal join names a removed table.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void EqualJoinsOnMergedSelfJoinKeepStricterNullComparison([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("MergedSelfJoinNullKey", Parent.Where(p => p.ParentID <= 3));

			var keyed = table.HasUniqueKey(p => p.Value1);

			var query =
				from a in db.Person
				join b in db.Person on a.ID equals b.ID
				from c in db.Parent.RightJoin(c => c.ParentID == a.ID)
				from r1 in keyed.InnerJoin(r => r.Value1 == b.ID)
				from r2 in keyed.InnerJoin(r => r.Value1 == b.ID && r.Value1 != null)
				select new { c.ParentID, ID1 = r1.ParentID, ID2 = r2.ParentID };

			var expected =
				from c in Parent
				join a in Person on c.ParentID equals a.ID
				join r in Parent.Where(r => r.ParentID <= 3) on a.ID equals r.Value1
				select new { c.ParentID, ID1 = r.ParentID, ID2 = r.ParentID };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);
		}

		// `l.FirstName = r.FirstName` can only be moved to WHERE as a check of `l.FirstName`, which is NULL in the rows the
		// RIGHT JOIN adds, although the column itself is not nullable.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void SelfJoinOnNotNullColumnsBeforeRightJoinKeepsItsRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Person
				join r in db.Person on new { l.ID, l.FirstName } equals new { r.ID, r.FirstName }
				from p in db.Parent.RightJoin(p => p.ParentID == r.ID)
				select new { ID = (int?)l.ID, p.ParentID };

			var expected =
				from p in Parent
				select new
				{
					ID = Person
						.Where(l => l.ID == p.ParentID)
						.Select(l => (int?)l.ID)
						.FirstOrDefault(),
					p.ParentID,
				};

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedDelete)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "in query expression 'EXISTS(")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "in query expression 'EXISTS(")]
		public void DeleteOverSelfJoinBeforeRightJoinDeletesItsRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinBeforeRightJoin", Parent);

			var query =
				from l in db.Person
				join r in db.Person.HasUniqueKey(p => p.MiddleName) on l.MiddleName equals r.MiddleName
				from p in table.RightJoin(p => p.ParentID == r.ID)
				where p.ParentID > 2
				select p;

			query.Delete();

			AreEqual(
				Parent
					.Where(p => p.ParentID <= 2)
					.Select(p => p.ParentID),
				table
					.Select(p => p.ParentID));
		}

		// The RIGHT JOIN adds the persons without a parent. The second join finds nothing for them.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "leftJoin", AlsoWhenValue = false)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin, AlsoWhenParameter = "leftJoin", AlsoWhenValue = false)]
		public void JoinAfterEqualRightJoinFindsOnlyMatchedRows([DataSources] string context, [Values] bool leftJoin, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var joinType = leftJoin ? SqlJoinType.Left : SqlJoinType.Inner;

			var query =
				from p in db.Parent
				from a in db.Person.RightJoin(a => a.ID == p.Value1)
				from b in db.Person.Join(joinType, b => b.ID == p.Value1)
				select new { ParentID = (int?)p.ParentID, A = a.ID, B = (int?)b.ID };

			var expected =
				from a in Person
				from p in Parent
					.Where(p => p.Value1 == a.ID)
					.DefaultIfEmpty()
				where leftJoin || p != null
				select new { ParentID = p?.ParentID, A = a.ID, B = p?.Value1 };

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);
		}

		// No key is NULL here, so the filter "IS NOT NULL" is wrong only for the rows that the last RIGHT JOIN adds.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void SelfJoinBetweenRightJoinsKeepsAddedRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinNoNullKey", Parent.Where(p => p.ParentID is 1 or 3 or 6));

			var keyed = table.HasUniqueKey(p => p.Value1);

			var query =
				from l in table
				from r1 in keyed.RightJoin(r => r.Value1 == l.Value1)
				from r2 in keyed.InnerJoin(r => r.Value1 == l.Value1 && r.Value1 != null)
				from c in db.Parent.RightJoin(c => c.ParentID == r2.ParentID)
				select new { c.ParentID, ID1 = (int?)r1.ParentID, ID2 = (int?)r2.ParentID };

			var expected =
				from c in Parent
				let id = c.ParentID is 1 or 3 or 6 ? c.ParentID : (int?)null
				select new { c.ParentID, ID1 = id, ID2 = id };

			// AssertQuery cannot run RightJoin and HasUniqueKey in memory
			AreEqual(expected, query);
		}

		// The FULL JOIN adds rows without the left side, between the equal joins or as the first of them.
		// native Access, SqlCe, MySQL / MariaDB and Sybase have no FULL JOIN
		[Test]
		public void EqualJoinsWithFullJoinDropUnmatchedRows([DataSources(TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllMySql, TestProvName.AllSybase)] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var between =
				from c in db.Child
				from a in db.Person.InnerJoin(a => a.ID == c.ParentID)
				from p in db.Parent.FullJoin(p => p.ParentID == c.ChildID - 10)
				from b in db.Person.InnerJoin(b => b.ID == c.ParentID)
				select new { c.ChildID, ParentID = (int?)p.ParentID, a.FirstName, b.LastName };

			var expectedBetween =
				from c in Child
				join b in Person on c.ParentID equals b.ID
				from p in Parent
					.Where(p => p.ParentID == c.ChildID - 10)
					.DefaultIfEmpty()
				select new { c.ChildID, ParentID = p?.ParentID, b.FirstName, b.LastName };

			// AssertQuery cannot run FullJoin in memory
			AreEqual(expectedBetween, between);

			var first =
				from p in db.Parent
				from a in db.Person.FullJoin(a => a.ID == p.Value1)
				from b in db.Person.InnerJoin(b => b.ID == p.Value1)
				select new { p.ParentID, a.FirstName, b.LastName };

			var expectedFirst =
				from p in Parent
				join b in Person on p.Value1 equals b.ID
				select new { p.ParentID, b.FirstName, b.LastName };

			// AssertQuery cannot run FullJoin in memory
			AreEqual(expectedFirst, first);
		}

		// native Access, SqlCe, MySQL / MariaDB and Sybase have no FULL JOIN
		[Test]
		public void SelfJoinOnNullableKeyBeforeFullJoinKeepsItsRows([DataSources(TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllMySql, TestProvName.AllSybase)] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var keyed = db.Parent.HasUniqueKey(p => new { p.ParentID, p.Value1 });

			var query =
				from l in db.Parent
				from r in keyed.InnerJoin(r => r.ParentID == l.ParentID && r.Value1 == l.Value1 && r.Value1 != null)
				from c in db.Child.FullJoin(c => c.ChildID == r.ParentID * 10 + 1)
				select new { ID = (int?)l.ParentID, ChildID = (int?)c.ChildID };

			var self = Parent
				.Where(p => p.Value1 != null)
				.ToArray();

			var expected = self
				.SelectMany(p => Child.Where(c => c.ChildID == p.ParentID * 10 + 1).DefaultIfEmpty(), (p, c) => new { ID = (int?)p.ParentID, ChildID = c?.ChildID })
				.Concat(Child.Where(c => !self.Any(p => c.ChildID == p.ParentID * 10 + 1)).Select(c => new { ID = (int?)null, ChildID = (int?)c.ChildID }));

			// AssertQuery cannot run FullJoin and HasUniqueKey in memory
			AreEqual(expected, query);
		}

		// The LEFT JOIN cannot take in the INNER JOIN: the rows that the RIGHT JOIN adds between them would stay.
		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = AccessSelfJoinWithRightJoin)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = AccessSelfJoinWithRightJoin)]
		public void InnerJoinAfterRightJoinStaysApartFromEqualLeftJoin([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from p in db.Parent
				from a in db.Person.LeftJoin(a => a.ID == p.Value1)
				from c in db.Child.RightJoin(c => c.ParentID == p.ParentID)
				from b in db.Person.InnerJoin(b => b.ID == p.Value1)
				select new { c.ChildID, a.FirstName, b.LastName };

			var expected =
				from c in Child
				join p in Parent on c.ParentID equals p.ParentID
				join b in Person on p.Value1 equals b.ID
				select new { c.ChildID, b.FirstName, b.LastName };

			// AssertQuery cannot run RightJoin in memory
			AreEqual(expected, query);
		}

		// The removed join compares different columns, so its condition has to stay: `l.FirstName = r.LastName` must not
		// turn into a comparison of a column with itself.
		[Test]
		public void SelfJoinOnKeyAndOtherColumnKeepsComparison([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Person
				join r in db.Person on new { l.ID, Name = l.FirstName } equals new { r.ID, Name = r.LastName }
				select new { l.ID, r.LastName };

			AssertQuery(query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);
		}

		[Test]
		public void SelfJoinOnKeyAndOtherNullableColumnKeepsComparison([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));

			var query =
				from l in db.Parent
				join r in db.Parent.HasUniqueKey(p => p.ParentID)
					on new { l.ParentID, Value = (int?)l.ParentID } equals new { r.ParentID, Value = r.Value1 }
				select new { l.ParentID, r.Value1 };

			var expected =
				from p in Parent
				where p.Value1 == p.ParentID
				select new { p.ParentID, p.Value1 };

			// AssertQuery cannot run HasUniqueKey in memory
			AreEqual(expected, query);

			query
				.GetTableSource()
				.Joins
				.Count
				.ShouldBe(optimizeJoins ? 0 : 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6760")]
		[ThrowsRequiresCorrelatedSubquery(simple: true, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedDelete, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		public void DeleteOverSelfJoinOnNullableColumnDeletesNullRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinDelete", Parent);

			var keyed = table.HasUniqueKey(p => p.ParentID);

			var query =
				from l in table
				join r in keyed on new { l.ParentID, l.Value1 } equals new { r.ParentID, r.Value1 }
				select l;

			query.Delete();

			table
				.Count()
				.ShouldBe(0);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedDelete, AlsoWhenParameter = "optimizeJoins", AlsoWhenValue = false)]
		public void DeleteOverSelfJoinOnOtherColumnKeepsOtherRows([DataSources] string context, [Values] bool optimizeJoins)
		{
			using var db    = GetDataContext(context, o => o.UseOptimizeJoins(optimizeJoins));
			using var table = db.CreateLocalTable("SelfJoinOtherColumn", Parent);

			var keyed = table.HasUniqueKey(p => p.ParentID);

			var query =
				from l in table
				join r in keyed on new { l.ParentID, Value = (int?)l.ParentID } equals new { r.ParentID, Value = r.Value1 }
				select l;

			query.Delete();

			// AssertQuery would read both sides from the table after the DELETE
			AreEqual(
				Parent
					.Where(p => p.Value1 != p.ParentID)
					.Select(p => p.ParentID),
				table
					.Select(p => p.ParentID));
		}

		[Table(Name = "Person")]
		public class PersonEntity
		{
			[Column]
			[PrimaryKey]
			[Identity]
			public int Id { get; set; }

			[Column]
			public string? Name { get; set; }
		}

		[Table(Name = "Adress")]
		public class AdressEntity
		{
			[Column]
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public int PersonId { get; set; }
		}

		[Test]
		public void JoinWithHint([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var query = from p in db.GetTable<PersonEntity>().With("READUNCOMMITTED")
						join a in db.GetTable<AdressEntity>().With("READUNCOMMITTED")
						 on p.Id equals a.Id //PK column
						select p;

			Assert.That(query.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[ActiveIssue(2452, ErrorMessage = "Assert.That(query.GetTableSource().Joins, Is.Empty)", Details = "Enable when new hints design will be ready.")]
		[Test]
		public void SelfJoinWithHint([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var query = from p in db.GetTable<AdressEntity>().With("READUNCOMMITTED")
						join a in db.GetTable<AdressEntity>().With("READUNCOMMITTED")
						 on p.Id equals a.Id //PK column
						select p;

			Assert.That(query.GetTableSource().Joins, Is.Empty);
		}

		[Test]
		public void SelfJoinWithDifferentHint([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var query =
					from p in db.GetTable<AdressEntity>().With("NOLOCK")
					join a in db.GetTable<AdressEntity>().With("READUNCOMMITTED")
					on p.Id equals a.Id //PK column
					select p;

			Assert.That(query.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		class BillClient
		{
			public int     Id   { get; set; }
			public string? Name { get; set; }
		}

		class BillClientWithKey
		{
			[PrimaryKey]
			public int     Id   { get; set; }
			public string? Name { get; set; }
		}

		class ClientBill : IClientBill
		{
			public int  Id       { get; set; }
			public int? IdClient { get; set; }

			[Association(ThisKey = nameof(IdClient), OtherKey = nameof(Client.Id), CanBeNull = false)]
			public BillClient Client { get; set; } = null!;

			[Association(ThisKey = nameof(IdClient), OtherKey = nameof(BillClientWithKey.Id), CanBeNull = false)]
			public BillClientWithKey KeyedClient { get; set; } = null!;
		}

		interface IClientBill
		{
			int  Id       { get; set; }
			int? IdClient { get; set; }

			public BillClient        Client      { get; set; }
			public BillClientWithKey KeyedClient { get; set; }
		}

		class BillPosition : IBillPosition
		{
			public int Id { get; set; }
			public int? IdBill { get; set; }

			[Association(ThisKey = nameof(IdBill), OtherKey = nameof(ClientBill.Id), CanBeNull = false)]
			public ClientBill Bill { get; set; } = null!;
		}

		interface IBillPosition
		{
			int Id { get; set; }
			int? IdBill { get; set; }

			public ClientBill Bill { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4790")]
		public void FilterByInterfaceAssociationNoKey([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<BillClient>();
			using var t2 = db.CreateLocalTable<ClientBill>();

			var query = from bill in Filter(db.GetTable<ClientBill>(), "Abc") select new { bill.Client.Name };

			query.ToArray();

			var sql = query.GetSelectQuery();
			Assert.That(sql.GetTableSource().Joins, Has.Count.EqualTo(1));

			static IQueryable<TBill> Filter<TBill>(IQueryable<TBill> query, string clientName)
				where TBill : IClientBill
			{
				return query.Where(b => b.Client.Name == clientName);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4790")]
		public void FilterByInterfaceJoinNoKey([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<BillClient>();
			using var t2 = db.CreateLocalTable<ClientBill>();

			var query = from bill in Filter(db, db.GetTable<ClientBill>(), "Abc")
						join client in t1
						on bill.IdClient equals client.Id
						select client.Name;

			query.ToArray();

			var sql = query.GetSelectQuery();
			// we cannot remove explicit join if we don't known cardinality
			Assert.That(sql.GetTableSource().Joins, Has.Count.EqualTo(2));

			static IQueryable<TBill> Filter<TBill>(IDataContext db, IQueryable< TBill> query, string clientName)
				where TBill : IClientBill
			{
				return from bill in query
					   join client in db.GetTable<BillClient>()
					   on bill.IdClient equals client.Id
					   where client.Name == clientName
					   select bill;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4790")]
		public void FilterByInterfaceAssociationWithKey([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<BillClientWithKey>();
			using var t2 = db.CreateLocalTable<ClientBill>();

			var query = from bill in Filter(db.GetTable<ClientBill>(), "Abc") select new { bill.KeyedClient.Name };

			query.ToArray();

			var sql = query.GetSelectQuery();
			Assert.That(sql.GetTableSource().Joins, Has.Count.EqualTo(1));

			static IQueryable<TBill> Filter<TBill>(IQueryable<TBill> query, string clientName)
				where TBill : IClientBill
			{
				return query.Where(b => b.KeyedClient.Name == clientName);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4790")]
		public void FilterByInterfaceJoinWithKey([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<BillClientWithKey>();
			using var t2 = db.CreateLocalTable<ClientBill>();

			var query = from bill in Filter(db, db.GetTable<ClientBill>(), "Abc")
						join client in t1
						on bill.IdClient equals client.Id
						select client.Name;

			query.ToArray();

			var sql = query.GetSelectQuery();
			Assert.That(sql.GetTableSource().Joins, Has.Count.EqualTo(1));

			static IQueryable<TBill> Filter<TBill>(IDataContext db, IQueryable<TBill> query, string clientName)
				where TBill : IClientBill
			{
				return from bill in query
					   join client in db.GetTable<BillClientWithKey>()
					   on bill.IdClient equals client.Id
					   where client.Name == clientName
					   select bill;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4790")]
		public void FilterByInterfaceAssociationNested([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<BillClient>();
			using var t2 = db.CreateLocalTable<ClientBill>();
			using var t3 = db.CreateLocalTable<BillPosition>();

			var query = from position in Filter(db.GetTable<BillPosition>(), "Abc") select new { position.Bill.Client.Name };

			query.ToArray();

			var sql = query.GetSelectQuery();
			Assert.That(sql.GetTableSource().Joins, Has.Count.EqualTo(2));

			static IQueryable<TPosition> Filter<TPosition>(IQueryable<TPosition> query, string clientName)
				where TPosition : IBillPosition
			{
				return query.Where(p => p.Bill.Client.Name == clientName);
			}
		}

		#region Left join to grouping with computed key

		[Table]
		sealed class InventoryItem
		{
			[Column(CanBeNull = false, IsPrimaryKey = true)] public string No { get; set; } = null!;
		}

		[Table]
		sealed class StockEntry
		{
			[Column(IsPrimaryKey = true)] public int    Id       { get; set; }
			[Column]                      public string Code     { get; set; } = null!;
			[Column]                      public int    Quantity { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5799")]
		public void LeftJoinToGroupingWithComputedKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			using var t1 = db.CreateLocalTable([new InventoryItem { No = "ITM" }]);
			using var t2 = db.CreateLocalTable([new StockEntry { Id = 1, Code = "ITM-A", Quantity = 5 }]);

			// LEFT JOIN a grouping whose key is a computed expression, not a plain column
			var query =
				from item in t1
				from g in t2.GroupBy(s => s.Code.Substring(0, 3)).LeftJoin(g => g.Key == item.No)
				select new { item.No, Qty = g.Sum(s => s.Quantity) };

			var rows = query.ToList();

			rows.Count.ShouldBe(1);
			rows[0].No.ShouldBe("ITM");
			rows[0].Qty.ShouldBe(5);
			db.LastQuery!.ShouldContain("LEFT JOIN");

			// Count() drops the joined columns from the projection, which engages left-join removal.
			// The grouping key is unique, so the join preserves cardinality and can be dropped.
			query.Count().ShouldBe(1);
			db.LastQuery!.ShouldNotContain("LEFT JOIN");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5799")]
		public void LeftJoinToDistinctWithComputedKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			using var t1 = db.CreateLocalTable([new InventoryItem { No = "ITM" }]);
			using var t2 = db.CreateLocalTable([new StockEntry { Id = 1, Code = "ITM-A", Quantity = 5 }]);

			// DISTINCT contributes its projected column expressions as a keyset, so a computed
			// projection puts a non-reducible element there just as a GROUP BY item does.
			var distinct = t2.Select(s => s.Code.Substring(0, 3)).Distinct();

			var query =
				from item in t1
				from d in distinct.LeftJoin(d => d == item.No)
				select new { item.No, Key = d };

			var rows = query.ToList();

			rows.Count.ShouldBe(1);
			rows[0].No.ShouldBe("ITM");
			rows[0].Key.ShouldBe("ITM");

			// The keyset spans the whole DISTINCT projection and the join matches only part of it,
			// so the join must be kept - resolving that must not throw.
			query.Count().ShouldBe(1);
			db.LastQuery!.ShouldContain("LEFT JOIN");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5799")]
		public void LeftJoinToSourceWithComputedUniqueKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			using var t1 = db.CreateLocalTable([new InventoryItem { No = "ITM" }]);
			using var t2 = db.CreateLocalTable([new StockEntry { Id = 1, Code = "ITM", Quantity = 5 }]);

			// HasUniqueKey writes the raw selector into the source's unique keys, reaching the same
			// keyset walk without any subquery at all.
			var query =
				from item in t1
				from s in t2.HasUniqueKey(s => s.Code.Substring(0, 3)).LeftJoin(s => s.Code == item.No)
				select new { item.No, Qty = (int?)s.Quantity };

			var rows = query.ToList();

			rows.Count.ShouldBe(1);
			rows[0].Qty.ShouldBe(5);

			query.Count().ShouldBe(1);
		}

		#endregion

		// YDB accepts only equalities in JOIN ON: the range forms below throw there after the `=` forms pass
		const string YdbNonEqualityJoinOn = "conjunction of equality predicates";

		// ACE starts this message with `JOIN`, Jet with `Join`
		const string AccessSelfJoinWithRightJoin = "expression not supported";

		const string AccessJoinOnTwoTables = "expression not supported";

		// A conditional projection of an outer-joined source reads NULL for an outer row without a match. Lifting the
		// projection out of the joined subquery evaluates it over the NULL-extended row instead, where `Value1 IS NULL`
		// holds, so the last parent (no ParentID + 1) reads "none".
		[Test]
		public void OuterJoinedConditionalProjectionReadsNullWithoutMatch([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var plain =
				from p in db.Parent
				from x in db.Parent
					.Where(q => q.ParentID == p.ParentID + 1)
					.Select(q => q.Value1 == null ? "none" : null)
					.DefaultIfEmpty()
				select new { p.ParentID, X = x };

			AssertQuery(plain);

			var subQuery =
				from p in db.Parent
				from x in db.Parent
					.Where(q => q.ParentID == p.ParentID + 1)
					.Select(q => q.Value1 == null ? "none" : null)
					.AsSubQuery()
					.DefaultIfEmpty()
				select new { p.ParentID, X = x };

			AssertQuery(subQuery);
		}

		// Where `||` skips a NULL operand (Oracle), a concat lifted out of the joined subquery reads '!' over the
		// NULL-extended row instead of NULL. Only a person with a middle name matches, so providers whose concat
		// propagates NULL return the same rows.
		[Test]
		public void OuterJoinedConcatProjectionReadsNullWithoutMatch([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				from x in db.Person
					.Where(q => q.ID == p.ID + 1 && q.MiddleName != null)
					.Select(q => Sql.Concat(q.MiddleName, "!"))
					.DefaultIfEmpty()
				select new { p.ID, X = x };

			AssertQuery(query);
		}

		// A RIGHT or FULL join inside the outer-joined subquery yields rows without its main source, so the NULL
		// marker of the lifted projection cannot come from the main source alone: a parent without children would
		// read NULL instead of its value. The compared column of the `=` or the range condition is the marker; the OR
		// condition has none, so the marker comes from the sources of the subquery.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSubqueryWithRightJoinKeepsMatchedValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub = db.Child
				.RightJoin(db.Parent, (c, p) => c.ParentID == p.ParentID, (c, p) => new { p.ParentID, Flag = p.Value1 > 4 ? "big" : null });

			// AssertQuery cannot run RightJoin in memory
			var expected =
				from x in Parent
				from c in Child
					.Where(c => c.ParentID == x.ParentID)
					.Select(c => (Child?)c)
					.DefaultIfEmpty()
				select new { x.ParentID, Flag = x.Value1 > 4 ? "big" : null };

			var query =
				from x in db.Parent
				from s in sub
					.Where(s => s.ParentID == x.ParentID)
					.DefaultIfEmpty()
				select new { x.ParentID, s.Flag };

			AreEqual(expected, query);

			var leftJoinQuery =
				from x in db.Parent
				from s in sub.LeftJoin(s => s.ParentID == x.ParentID)
				select new { x.ParentID, s.Flag };

			AreEqual(expected, leftJoinQuery);

			var rangeQuery =
				from x in db.Parent
				from s in sub
					.Where(s => s.ParentID >= x.ParentID && s.ParentID <= x.ParentID)
					.DefaultIfEmpty()
				select new { x.ParentID, s.Flag };

			AreEqual(expected, rangeQuery);

			var orQuery =
				from x in db.Parent
				from s in sub
					.Where(s => s.ParentID == x.ParentID || s.ParentID == -1)
					.DefaultIfEmpty()
				select new { x.ParentID, s.Flag };

			AreEqual(expected, orQuery);
		}

		// native Access, SqlCe, MySQL / MariaDB and Sybase have no FULL JOIN
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSubqueryWithFullJoinKeepsMatchedValue([DataSources(TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllMySql, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var sub = db.Child
				.FullJoin(db.Parent, (c, p) => c.ParentID == p.ParentID, (c, p) => new { ParentID = (int?)p.ParentID, Flag = p.Value1 > 4 ? "big" : null });

			// AssertQuery cannot run FullJoin in memory
			var expected =
				from x in Parent
				from c in Child
					.Where(c => c.ParentID == x.ParentID)
					.Select(c => (Child?)c)
					.DefaultIfEmpty()
				select new { x.ParentID, Flag = x.Value1 > 4 ? "big" : null };

			var query =
				from x in db.Parent
				from s in sub
					.Where(s => s.ParentID == x.ParentID)
					.DefaultIfEmpty()
				select new { x.ParentID, s.Flag };

			AreEqual(expected, query);

			var rangeQuery =
				from x in db.Parent
				from s in sub
					.Where(s => s.ParentID >= x.ParentID && s.ParentID <= x.ParentID)
					.DefaultIfEmpty()
				select new { x.ParentID, s.Flag };

			AreEqual(expected, rangeQuery);

			var orQuery =
				from x in db.Parent
				from s in sub
					.Where(s => s.ParentID == x.ParentID || s.ParentID == -1)
					.DefaultIfEmpty()
				select new { x.ParentID, s.Flag };

			AreEqual(expected, orQuery);
		}

		// The subquery side of a RIGHT join keeps every row: a lifted projection reads its value also for a row the ON
		// condition does not match, here parents 2 and 4 with NULL in the compared column.
		[Test]
		public void RightJoinedSubqueryKeepsUnmatchedValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub = db.Parent
				.Select(p => new { p.ParentID, p.Value1, Flag = p.Value1 == null ? "none" : null });

			var query =
				from x in db.Parent
				from s in sub.RightJoin(s => s.Value1 == x.ParentID)
				select new { s.ParentID, s.Flag };

			// AssertQuery cannot run RightJoin in memory
			var expected =
				from p in Parent
				select new { p.ParentID, Flag = p.Value1 == null ? "none" : null };

			AreEqual(expected, query);
		}

		[Table]
		sealed class NullableOnlyRow
		{
			// YDB requires every table to have a primary key
			[Column, PrimaryKey(Configuration = ProviderName.Ydb)]
			public int? A { get; set; }
			[Column] public int? B { get; set; }
		}

		sealed class KeyedNullableRow
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int? A  { get; set; }
			[Column]     public int? B  { get; set; }
		}

		// The joined source has no non-nullable column to mark a matched row. The projection references a sibling
		// source, so it cannot stay in a derived table under a LEFT JOIN, and it still reads NULL for an outer row
		// without a match (ChildID 22).
		[Test]
		public void OuterJoinedSiblingProjectionWithoutNotNullColumn([DataSources] string context)
		{
			NullableOnlyRow[] rows = [new() { A = 11, B = null }, new() { A = 21, B = 1 }];

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			var query =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A == c.ChildID)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(query);
		}

		// The source has no non-nullable column, but the range condition compares one with a never-NULL value, so a
		// matched row has it: it marks the row on every database. Native Access and Oracle 11 read the sibling value for an
		// unmatched row as long as the only marker was the constant one (#6534).
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSiblingProjectionMarkedByRangeCondition([DataSources] string context)
		{
			NullableOnlyRow[] rows = [new() { A = 11, B = null }, new() { A = 21, B = 1 }];

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			var query =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A >= c.ChildID && n.A <= c.ChildID)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(query);
		}

		// No column marks a matched row: the source has no non-nullable one, and the comparisons of the OR condition do not
		// each hold on a matched row. The FROM moves into a subquery with a constant marker; native Access does not NULL-extend
		// a constant, so there the wrapper is skipped and the column is lifted unguarded, reading the sibling value.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		[ActiveIssue(6534, Configurations = [TestProvName.AllNativeAccess], ErrorMessage = "{ ChildID = 22, N =  } <> { ChildID = 22, N = 2 }")]
		public void OuterJoinedSiblingProjectionWithoutAnyMarker([DataSources] string context)
		{
			NullableOnlyRow[] rows = [new() { A = 11, B = null }, new() { A = 21, B = 1 }];

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			var query =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A == c.ChildID || n.A == -1)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(query);
		}

		// As OuterJoinedSiblingProjectionWithoutAnyMarker over a DISTINCT source: a column added to it must not change its
		// rows, so the marker is a constant column of the DISTINCT subquery itself and not the key, which differs between
		// the two equal rows.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		[ActiveIssue(6534, Configurations = [TestProvName.AllNativeAccess], ErrorMessage = "{ ChildID = 22, N =  } <> { ChildID = 22, N = 2 }")]
		public void OuterJoinedSiblingProjectionOverDistinctWithoutAnyMarker([DataSources] string context)
		{
			KeyedNullableRow[] rows =
			[
				new() { Id = 1, A = 11, B = null },
				new() { Id = 2, A = 21, B = 1 },
				new() { Id = 3, A = 21, B = 1 },
			];

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			var query =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Select(n => new { n.A, n.B })
					.Distinct()
					.Where(n => n.A == c.ChildID || n.A == -1)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(query);
		}

		// With `=` or a range in the ON condition the marker is the compared CTE column; with an OR condition, which has
		// none, it is a non-nullable CTE column.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSiblingProjectionOverCte([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.Where(c => c.ChildID > 0)
				.AsCte();

			var query =
				from p in db.Parent
				where p.ParentID == 1 || p.ParentID == 4 || p.ParentID == 5
				from x in cte
					.Where(cc => cc.ParentID == p.ParentID)
					.Select(cc => cc.ChildID > 40 ? (int?)p.Value1 : p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, X = x };

			AssertQuery(query);

			var rangeQuery =
				from p in db.Parent
				where p.ParentID == 1 || p.ParentID == 4 || p.ParentID == 5
				from x in cte
					.Where(cc => cc.ParentID >= p.ParentID && cc.ParentID <= p.ParentID)
					.Select(cc => cc.ChildID > 40 ? (int?)p.Value1 : p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, X = x };

			AssertQuery(rangeQuery);

			var orQuery =
				from p in db.Parent
				where p.ParentID == 1 || p.ParentID == 4 || p.ParentID == 5
				from x in cte
					.Where(cc => cc.ParentID == p.ParentID || cc.ParentID == -1)
					.Select(cc => cc.ChildID > 40 ? (int?)p.Value1 : p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, X = x };

			AssertQuery(orQuery);

			// ChildID comes from a source the CTE body outer-joins: it is NULL on a row of the CTE
			var joinedCte =
				(
					from pp in db.Parent
					from cc in db.Child
						.Where(cc => cc.ParentID == pp.ParentID)
						.DefaultIfEmpty()
					select new { ChildID = (int?)cc.ChildID, pp.Value1 }
				)
				.AsCte();

			var joinedQuery =
				from p in db.Parent
				where p.ParentID == 1 || p.ParentID == 4 || p.ParentID == 5
				from x in joinedCte
					.Where(cc => cc.Value1 >= p.ParentID && cc.Value1 <= p.ParentID)
					.Select(cc => cc.ChildID > 40 ? (int?)p.Value1 : p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, X = x };

			AssertQuery(joinedQuery);

			// an OR condition takes no marker, so the CTE column has to be refused as nullable here
			var joinedOrQuery =
				from p in db.Parent
				where p.ParentID == 1 || p.ParentID == 4 || p.ParentID == 5
				from x in joinedCte
					.Where(cc => cc.Value1 == p.ParentID || cc.Value1 == -1)
					.Select(cc => cc.ChildID > 40 ? (int?)p.Value1 : p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, X = x };

			AssertQuery(joinedOrQuery);
		}

		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSiblingProjectionOverConcat([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var union = db.Parent
				.Where(p => p.ParentID < 3)
				.Concat(db.Parent.Where(p => p.ParentID > 5));

			var query =
				from c in db.Child
				where c.ParentID == 1 || c.ParentID == 2 || c.ParentID == 3 || c.ParentID == 6
				from v in union
					.Where(q => q.ParentID == c.ParentID)
					.Select(q => q.Value1 == null ? (int?)c.ChildID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);

			var rangeQuery =
				from c in db.Child
				where c.ParentID == 1 || c.ParentID == 2 || c.ParentID == 3 || c.ParentID == 6
				from v in union
					.Where(q => q.ParentID >= c.ParentID && q.ParentID <= c.ParentID)
					.Select(q => q.Value1 == null ? (int?)c.ChildID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(rangeQuery);

			var orQuery =
				from c in db.Child
				where c.ParentID == 1 || c.ParentID == 2 || c.ParentID == 3 || c.ParentID == 6
				from v in union
					.Where(q => q.ParentID == c.ParentID || q.ParentID == -1)
					.Select(q => q.Value1 == null ? (int?)c.ChildID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(orQuery);
		}

		// native Access rejects the FROM-less selects of a VALUES source inside a derived table
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSiblingProjectionOverValues([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			NullableOnlyRow[] rows = [new() { A = 11, B = null }, new() { A = 21, B = 1 }];

			using var db = GetDataContext(context);

			var values = rows.AsQueryable(db);

			var query =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in values
					.Where(n => n.A == c.ChildID)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(query);

			var rangeQuery =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in values
					.Where(n => n.A >= c.ChildID && n.A <= c.ChildID)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(rangeQuery);
		}

		// The OR condition takes no marker, so the VALUES source moves into a subquery with a constant marker, as in
		// OuterJoinedSiblingProjectionWithoutAnyMarker.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSiblingProjectionOverValuesWithoutAnyMarker([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			NullableOnlyRow[] rows = [new() { A = 11, B = null }, new() { A = 21, B = 1 }];

			using var db = GetDataContext(context);

			var values = rows.AsQueryable(db);

			var query =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in values
					.Where(n => n.A == c.ChildID || n.A == -1)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(query);
		}

		// `!(n.A < c.ChildID)` is inverted into `n.A >= c.ChildID` that also matches a NULL A, so A cannot mark a matched
		// row: the row with a NULL A matches every child and reads its ParentID.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSiblingProjectionInvertedRangeKeepsNullColumnRow([DataSources] string context)
		{
			NullableOnlyRow[] rows = [new() { A = null, B = null }, new() { A = 100, B = 1 }];

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			var query =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => !(n.A < c.ChildID))
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(query);
		}

		// Each ordering operator marks a matched row on its own: the other bound of each range sits in an OR group,
		// which marks nothing. ChildID 22 has no match and reads NULL.
		[Test]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = YdbNonEqualityJoinOn)]
		public void OuterJoinedSiblingProjectionMarkedByEachOrderingOperator([DataSources] string context)
		{
			NullableOnlyRow[] rows = [new() { A = 11, B = null }, new() { A = 21, B = 1 }];

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			var greater =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A > c.ChildID - 1 && (n.A <= c.ChildID || n.A == -100))
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(greater);

			var greaterOrEqual =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A >= c.ChildID && (n.A < c.ChildID + 1 || n.A == -100))
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(greaterOrEqual);

			var less =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A < c.ChildID + 1 && (n.A >= c.ChildID || n.A == -100))
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(less);

			var lessOrEqual =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A <= c.ChildID && (n.A > c.ChildID - 1 || n.A == -100))
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(lessOrEqual);

			// the compared column on the right of both comparisons
			var columnOnRight =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => c.ChildID <= n.A && c.ChildID >= n.A)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(columnOnRight);

			// the marker comes from the WHERE of the joined query, the ON condition is an OR
			var inWhere =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21 || c.ChildID == 22
				from n in t
					.Where(n => n.A > 0)
					.Where(n => n.A == c.ChildID || n.A == -1)
					.Select(n => n.B == null ? (int?)c.ParentID : null)
					.DefaultIfEmpty()
				select new { c.ChildID, N = n };

			AssertQuery(inWhere);
		}

		// The builder builds the guard from a provider flag, before any SQL is generated: SQLite covers the general arm, LibRed
		// shows the flag reaching the builder, and .LinqService takes the guarded SQL through the remote path. Native Access
		// and Oracle 11 still read the enclosing value on these shapes: Oracle 11 does not NULL-extend the constant marker the
		// guard tests, and native Access keeps its old markers (see the Access test below).
		[Test]
		public void OuterSourceProjectionReadsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			// The outer-joined sequence projects a value of an enclosing source. The value does not come from the joined
			// query, so the join does not NULL-extend it: children 61-66 and 77 have no grandchildren and read null.
			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.Value1)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void NonNullableOuterSourceProjectionReadsDefaultWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			// A non-nullable outer value must not serve as the row-exists marker either
			var nullable =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (int?)p.ParentID)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(nullable);

			var notNullable =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.ParentID)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(notNullable);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void NonNullableOuterSourceProjectionReadsExplicitDefaultWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			// An explicit default is chosen by the row-exists marker alone, so a non-nullable outer value must not be that
			// marker: children 61-66 and 77 have no grandchildren and read -1
			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.ParentID)
					.DefaultIfEmpty(-1)
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterAndOwnMembersReadNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => new { P = p.Value1, G = g.GrandChildID })
					.DefaultIfEmpty()
				select new
				{
					c.ChildID,
					v.P,
					v.G,
				};

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionFiltersAsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.Value1)
					.DefaultIfEmpty()
				where v == null
				select c.ChildID;

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionCountsAsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (int?)p.ParentID)
					.DefaultIfEmpty()
				group v by c.ParentID into gr
				select new
				{
					gr.Key,
					Missing = gr.Count(x => x == null),
				};

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionGroupsAsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (int?)p.ParentID)
					.DefaultIfEmpty()
				group c by v into gr
				select new
				{
					gr.Key,
					Count = gr.Count(),
				};

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterEntityProjectionIsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p)
					.DefaultIfEmpty()
				select new
				{
					c.ChildID,
					IsMissing = v == null,
				};

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision. Native Access and Oracle 11
		// fail differently here: they cannot convert DefaultIfEmpty().Max() over this projection to SQL, before or after the fix
		[Test]
		public void OuterSourceProjectionAggregatesOverEmptySequence([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var oneRow =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				select new
				{
					c.ChildID,
					Max = db.GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.Select(g => (int?)p.ParentID)
						.DefaultIfEmpty()
						.Max(),
				};

			AssertQuery(oneRow);

			var grouped =
				from c in db.Child
				join g in db.GrandChild on c.ChildID equals g.ChildID into gj
				select new
				{
					c.ChildID,
					Max = gj
						.Select(x => (int?)c.ParentID)
						.DefaultIfEmpty()
						.Max(),
				};

			AssertQuery(grouped);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionAggregatesOverExplicitDefault([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			// DefaultIfEmpty(x) in a projection builds a one-row LEFT JOIN: one result per child, -1 for the children without
			// grandchildren
			var nullable =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				select new
				{
					c.ChildID,
					Max = db.GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.Select(g => (int?)p.ParentID)
						.DefaultIfEmpty(-1)
						.Max(),
				};

			AssertQuery(nullable);

			var notNullable =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				select new
				{
					c.ChildID,
					Max = db.GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.Select(g => p.ParentID)
						.DefaultIfEmpty(-1)
						.Max(),
				};

			AssertQuery(notNullable);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionThroughAssociationReadsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in p.Children
				from v in c.GrandChildren
					.Select(g => p.Value1)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			// AssertQuery cannot follow the associations on its expected side, so the expected rows join the model collections
			var expected =
				from p in Parent
				from c in Child
				where c.ParentID == p.ParentID
				from v in GrandChild
					.Where(g => g.ParentID == c.ParentID && g.ChildID == c.ChildID)
					.Select(g => p.Value1)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AreEqual(expected, query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionThroughGroupJoinReadsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				join g in db.GrandChild on c.ChildID equals g.ChildID into gj
				from v in gj
					.Select(x => (int?)c.ParentID)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionThroughLeftJoinReadsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Select(g => new { g.ChildID, P = p.Value1 })
					.LeftJoin(g => g.ChildID == c.ChildID)
				select new { c.ChildID, v.P };

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionAfterTakeReadsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.Value1)
					.Take(1)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionInEagerLoadReadsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				select new
				{
					c.ChildID,
					Values = db.GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.Select(g => p.Value1)
						.DefaultIfEmpty()
						.ToArray(),
				};

			AssertQuery(query);
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionOrdersAsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (int?)p.ParentID)
					.DefaultIfEmpty()
				orderby v ?? -1, c.ChildID
				select c.ChildID;

			// AssertQuery compares without order, so the expected order comes from the model collections
			var expected =
				from p in Parent
				from c in Child
				where c.ParentID == p.ParentID
				from v in GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (int?)p.ParentID)
					.DefaultIfEmpty()
				orderby v ?? -1, c.ChildID
				select c.ChildID;

			query
				.ToList()
				.ShouldBe(expected.ToList());
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision
		[Test]
		public void OuterSourceProjectionInsertsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<Parent>("OuterValueTarget");

			var source =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.Value1)
					.Take(1)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			source.Insert(table, r => new Parent { ParentID = r.ChildID, Value1 = r.V });

			var expected =
				from p in Parent
				from c in Child
				where c.ParentID == p.ParentID
				from v in GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.Value1)
					.Take(1)
					.DefaultIfEmpty()
				orderby c.ChildID
				select new { Id = c.ChildID, Value = v };

			table
				.OrderBy(r => r.ParentID)
				.Select(r => new { Id = r.ParentID, Value = r.Value1 })
				.ToList()
				.ShouldBe(expected.ToList());
		}

		// SQLite and LibRed, as OuterSourceProjectionReadsNullWithoutMatch: a builder decision. Native Access and Oracle 11
		// fail differently here: they cannot convert DefaultIfEmpty().Max() over this projection to SQL, before or after the fix
		[Test]
		public void OuterSourceProjectionAggregatesThroughAssociation([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in p.Children
				select new
				{
					c.ChildID,
					Max = c.GrandChildren
						.Select(g => (int?)p.ParentID)
						.DefaultIfEmpty()
						.Max(),
				};

			// AssertQuery cannot follow the associations on its expected side, so the expected rows join the model collections
			var expected =
				from p in Parent
				from c in Child
				where c.ParentID == p.ParentID
				select new
				{
					c.ChildID,
					Max = GrandChild
						.Where(g => g.ParentID == c.ParentID && g.ChildID == c.ChildID)
						.Select(g => (int?)p.ParentID)
						.DefaultIfEmpty()
						.Max(),
				};

			AreEqual(expected, query);
		}

		// Without a guard on the enclosing value nothing reads the join, so it is removed with its filter and parents 1 and 5
		// read their own ParentID (#6534). LibRed only: it took the unguarded native Access path, and SQLite has no APPLY.
		[Test]
		public void OuterSourceProjectionOverScalarSubqueryReadsNullWithoutMatch([IncludeDataSources(true, TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from v in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Max(c => (int?)c.ChildID))
					.Where(id => id > 11)
					.Select(id => new { P = (int?)p.ParentID })
					.DefaultIfEmpty()
				select new { p.ParentID, v.P };

			AssertQuery(query);
		}

		// Native Access does not NULL-extend the constant marker, so a sequence without a non-nullable value of its own keeps
		// the markers it always had. Only matched parents are read, because the unmatched ones still get the enclosing value
		// there; LibRed reads the same matched rows through the guard.
		[Test]
		public void OuterSourceProjectionKeepsMatchedRowsOnAccess([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			// a matched person with a NULL MiddleName must keep the enclosing value: the nullable MiddleName cannot guard it
			var values =
				from p in db.Parent
				where p.ParentID <= 4
				from v in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => new { x.MiddleName, P = p.Value1 })
					.DefaultIfEmpty()
				select new { p.ParentID, v.P };

			AssertQuery(values);

			// ...and must not read as missing
			var presence =
				from p in db.Parent
				where p.ParentID <= 4
				from v in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => new { x.MiddleName, P = (int?)p.ParentID })
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					IsMissing = v == null,
				};

			AssertQuery(presence);
		}

		// SQLite and Access: a non-nullable column of the sequence's own is the marker, which Access does NULL-extend, so Access
		// takes the fixed path here. Parents 5-7 have no person.
		[Test]
		public void OuterSourceProjectionGuardedByOwnNonNullableColumn([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var values =
				from p in db.Parent
				from v in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => new { x.ID, P = p.Value1 })
					.DefaultIfEmpty()
				select new { p.ParentID, v.P };

			AssertQuery(values);
		}

		// SQLite and Access, as OuterSourceProjectionGuardedByOwnNonNullableColumn: the own non-nullable column is the marker
		[Test]
		public void OuterSourceProjectionMarkedByOwnNonNullableColumn([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			// the enclosing non-nullable value comes first: it must not become the marker
			var presence =
				from p in db.Parent
				from v in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => new { P = p.ParentID, x.ID })
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					IsMissing = v == null,
				};

			AssertQuery(presence);
		}

		// No ErrorTypeName: the two SqlClient packages raise their own SqlException and share only the message.
		[ActiveIssue(3305, Configuration = TestProvName.AllSqlServer,
			ErrorMessage = "Invalid object name 'InventoryResourceDTO'.",
			Details = "Issue number taken from this test, whose own repro this is. The table the query names is never resolved on SQL Server.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3305")]
		public void MultiLevelLeftJoinsOverCteWithUniqueKeys([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var s = new DataConnection(context);
			using var t1 = s.CreateTempTable<ChannelDTO>();
			using var t2 = s.CreateTempTable<InventoryResourceDTO>();
			using var t3 = s.CreateTempTable<MaterialDTO>();
			using var t4 = s.CreateTempTable<WmsLoadCarrierDTO>();
			using var t5 = s.CreateTempTable<RefResourceStorageShelfDTO>();
			using var t6 = s.CreateTempTable<AisleDTO>();
			using var t7 = s.CreateTempTable<RefOutfeedTransportOrderResourceDTO>();
			using var t8 = s.CreateTempTable<InfeedAdvicePositionDTO>();
			using var t9 = s.CreateTempTable<StorageShelfDTO>();

			var channelQry = s.GetTable<ChannelDTO>();
			var inventoryResourceQry = s.GetTable<InventoryResourceDTO>().Where(x => x.Status < 99);
			var materialQry = s.GetTable<MaterialDTO>().HasUniqueKey(m => m.Id);
			var resourceQry = s.GetTable<WmsLoadCarrierDTO>().HasUniqueKey(c => c.Id);
			var refResourceStorageShelfDtos = s.GetTable<RefResourceStorageShelfDTO>().HasUniqueKey(b => b.StorageShelfID).HasUniqueKey(b => b.ResourceID);
			var storageShelfDtos = s.GetTable<StorageShelfDTO>().HasUniqueKey(f => new { f.ChannelID, f.DepthCoordinate });

			var inventoryResourceQryUsed = inventoryResourceQry
			   .Select(ir => new
			   {
				   RN = Sql.Ext.RowNumber().Over().PartitionBy(ir.ResourceID).OrderBy(ir.ResourceID).ToValue(),
				   Count = Sql.Ext.Count().Over().PartitionBy(ir.ResourceID).ToValue(),
				   CountLocked = Sql.Ext.Count(ir.ProductStatus > 0).Over().PartitionBy(ir.ResourceID).ToValue(),
				   IR = ir
			   }).AsCte()
			   .HasUniqueKey(ir => new { ir.IR.ResourceID, ir.RN });

			var query = from c in channelQry
						from a in s.GetTable<AisleDTO>().InnerJoin(a => c.AisleID == a.Id)
						from m in materialQry.LeftJoin(m => c.MaterialID == m.Id)

							#region Depth 1

						from a1 in storageShelfDtos.LeftJoin(a1 => c.Id == a1.ChannelID && 1 == a1.DepthCoordinate)
						from b1 in refResourceStorageShelfDtos.LeftJoin(b1 => a1.Id == b1.StorageShelfID)
						from c1 in resourceQry.LeftJoin(c1 => c1.Id == b1.ResourceID)
						from i1 in inventoryResourceQryUsed.LeftJoin(i1 => i1.IR.ResourceID == b1.ResourceID && i1.RN == 1)
						from m1 in materialQry.LeftJoin(m1 => m1.Id == i1.IR.MaterialID)

							#endregion

							#region Depth 2

						from a2 in storageShelfDtos.LeftJoin(a2 => c.Id == a2.ChannelID && 2 == a2.DepthCoordinate)
						from b2 in refResourceStorageShelfDtos.LeftJoin(b2 => a2.Id == b2.StorageShelfID)
						from c2 in resourceQry.LeftJoin(c2 => c2.Id == b2.ResourceID)
						from i2 in inventoryResourceQryUsed.LeftJoin(i2 => i2.IR.ResourceID == b2.ResourceID && i2.RN == 1)
						from m2 in materialQry.LeftJoin(m2 => m2.Id == i2.IR.MaterialID)

							#endregion

						select new ChannelInfoCombinedDTO
						{
							Id = c.Id,
							ChannelInfo = new ChannelInfoDTO
							{
								Id = c.Id,
								Channel = c,
								Aisle = new AisleDTO() { StrippedDownDTO = true, Id = a.Id, AisleNumber = a.AisleNumber, PlantID = a.PlantID, Name = a.Name },
								Material = new MaterialDTO { StrippedDownDTO = true, Id = m.Id, MaterialNumber = m.MaterialNumber, MaterialDescription_1 = m.MaterialDescription_1, MaterialDescription_2 = m.MaterialDescription_2, MaterialDescription_3 = m.MaterialDescription_3, CategoryABC = m.CategoryABC, CategoryCustoms = m.CategoryCustoms, CategoryDimensions = m.CategoryDimensions, CategoryQuality = m.CategoryQuality, CategoryTemperature = m.CategoryTemperature },
							},
							Shelf1 = (a1 != null ? new ShelfInfoDTO()
							{
								Id = a1.Id,
								LoadCarrier = new WmsLoadCarrierDTO { StrippedDownDTO = true, Id = c1.Id, Status = c1.Status, ResourceLabel = c1.ResourceLabel, CustomField1 = c1.CustomField1, CustomField2 = c1.CustomField2, CustomField3 = c1.CustomField3, CustomLong1 = c1.CustomLong1, CustomLong2 = c1.CustomLong2, CustomLong3 = c1.CustomLong3 },
								Material = new MaterialDTO { StrippedDownDTO = true, Id = m1.Id, MaterialNumber = m1.MaterialNumber, MaterialDescription_1 = m1.MaterialDescription_1, MaterialDescription_2 = m1.MaterialDescription_2, MaterialDescription_3 = m1.MaterialDescription_3, CategoryABC = m1.CategoryABC, CategoryCustoms = m1.CategoryCustoms, CategoryDimensions = m1.CategoryDimensions, CategoryQuality = m1.CategoryQuality, CategoryTemperature = m1.CategoryTemperature },
								InventoryResource = new InventoryResourceDTO { StrippedDownDTO = true, Id = i1.IR.Id, BatchNumber = i1.IR.BatchNumber, BundleUnit = i1.IR.BundleUnit, ProductStatus = i1.IR.ProductStatus, CustomField1 = i1.IR.CustomField1, CustomField2 = i1.IR.CustomField2, CustomField3 = i1.IR.CustomField3 },
								StorageShelf = new StorageShelfDTO { StrippedDownDTO = true, Id = a1.Id, Status = a1.Status, CategoryABC = a1.CategoryABC, HeightClass = a1.HeightClass },
								InventoryCount = (int)i1.Count,
								LockedMaterial = i1.CountLocked,
								ReservedForOutfeed = s.GetTable<RefOutfeedTransportOrderResourceDTO>().Any(x => x.ResourceID == c1.Id),
								ManuallyInfeededMaterial = inventoryResourceQryUsed.Any(x => x.IR.ResourceID == c1.Id && (x.IR.InfeedAdviceID == null || s.GetTable<InfeedAdvicePositionDTO>().Any(y => y.Id == x.IR.InfeedAdviceID && y.InfeedAdviceType ==1)))
							} : null),
							Shelf2 = (a2 != null ? new ShelfInfoDTO()
							{
								Id = a2.Id,
								LoadCarrier = new WmsLoadCarrierDTO { StrippedDownDTO = true, Id = c2.Id, Status = c2.Status, ResourceLabel = c2.ResourceLabel, CustomField1 = c2.CustomField1, CustomField2 = c2.CustomField2, CustomField3 = c2.CustomField3, CustomLong1 = c2.CustomLong1, CustomLong2 = c2.CustomLong2, CustomLong3 = c2.CustomLong3 },
								Material = new MaterialDTO { StrippedDownDTO = true, Id = m2.Id, MaterialNumber = m2.MaterialNumber, MaterialDescription_1 = m2.MaterialDescription_1, MaterialDescription_2 = m2.MaterialDescription_2, MaterialDescription_3 = m2.MaterialDescription_3, CategoryABC = m2.CategoryABC, CategoryCustoms = m2.CategoryCustoms, CategoryDimensions = m2.CategoryDimensions, CategoryQuality = m2.CategoryQuality, CategoryTemperature = m2.CategoryTemperature },
								InventoryResource = new InventoryResourceDTO { StrippedDownDTO = true, Id = i2.IR.Id, BatchNumber = i2.IR.BatchNumber, BundleUnit = i2.IR.BundleUnit, ProductStatus = i2.IR.ProductStatus, CustomField1 = i2.IR.CustomField1, CustomField2 = i2.IR.CustomField2, CustomField3 = i2.IR.CustomField3 },
								StorageShelf = new StorageShelfDTO { StrippedDownDTO = true, Id = a2.Id, Status = a2.Status, CategoryABC = a2.CategoryABC, HeightClass = a2.HeightClass },
								InventoryCount = (int)i2.Count,
								LockedMaterial = i2.CountLocked,
								ReservedForOutfeed = s.GetTable<RefOutfeedTransportOrderResourceDTO>().Any(x => x.ResourceID == c2.Id),
								ManuallyInfeededMaterial = inventoryResourceQryUsed.Any(x => x.IR.ResourceID == c2.Id && (x.IR.InfeedAdviceID == null || s.GetTable<InfeedAdvicePositionDTO>().Any(y => y.Id == x.IR.InfeedAdviceID && y.InfeedAdviceType ==1)))
							} : null),
						};

			var maxDepth = 1;
			var qry = query.Select(x => new ChannelInfoCombinedDTO() { Id = x.Id, ChannelInfo = x.ChannelInfo, Shelf1 = x.Shelf1 });

			if (maxDepth > 1)
				qry = query.Select(x => new ChannelInfoCombinedDTO() { Id = x.Id, ChannelInfo = x.ChannelInfo, Shelf1 = x.Shelf1, Shelf2 = x.Shelf2 });

			var lst = qry.ToList();

			var sql = s.LastQuery;
		}

		public class AisleDTO 
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual int Id { get; set; }
			public virtual int AisleNumber { get; set; }
			public virtual int PlantID { get; set; }
			public virtual string? Name { get; set; }
		}

		public class ChannelDTO
		{
			public virtual int Id { get; set; }
			public virtual int AisleID { get; set; }
			public virtual int MaterialID { get; set; }
		}

		public class ShelfInfoDTO
		{
			public virtual int Id { get; set; }
			public virtual WmsLoadCarrierDTO? LoadCarrier { get; set; }
			public virtual InventoryResourceDTO? InventoryResource { get; set; }
			public virtual MaterialDTO? Material { get; set; }
			public virtual StorageShelfDTO? StorageShelf { get; set; }
			public virtual int InventoryCount { get; set; }
			public virtual int LockedMaterial { get; set; }
			public virtual bool ReservedForOutfeed { get; set; }
			public virtual bool ManuallyInfeededMaterial { get; set; }
		}

		public class ChannelInfoCombinedDTO
		{
			public virtual int Id { get; set; }
			public virtual ChannelInfoDTO? ChannelInfo { get; set; }
			public virtual ShelfInfoDTO? Shelf1 { get; set; }
			public virtual ShelfInfoDTO? Shelf2 { get; set; }
		}

		public class ChannelInfoDTO
		{
			public virtual int Id { get; set; }
			public virtual ChannelDTO? Channel { get; set; }
			public virtual AisleDTO? Aisle { get; set; }
			public virtual MaterialDTO? Material { get; set; }
		}

		public class InfeedAdvicePositionDTO
		{
			public virtual int Id { get; set; }
			public virtual int InfeedAdviceType { get; set; }
			public virtual AisleDTO? Aisle { get; set; }
			public virtual MaterialDTO? Material { get; set; }
		}

		public class InventoryResourceDTO
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual int Id { get; set; }
			public virtual int Status { get; set; }
			public virtual int ResourceID { get; set; }
			public virtual int ProductStatus { get; set; }
			public virtual int BatchNumber { get; set; }
			public virtual int BundleUnit { get; set; }
			public virtual int CustomField1 { get; set; }
			public virtual int CustomField2 { get; set; }
			public virtual int CustomField3 { get; set; }
			public virtual int MaterialID { get; set; }
			public virtual int? InfeedAdviceID { get; set; }
		}

		public class MaterialDTO
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual int Id { get; set; }
			public virtual int MaterialNumber { get; set; }
			public virtual string? MaterialDescription_1 { get; set; }
			public virtual string? MaterialDescription_2 { get; set; }
			public virtual string? MaterialDescription_3 { get; set; }
			public virtual string? CategoryABC { get; set; }
			public virtual string? CategoryCustoms { get; set; }
			public virtual string? CategoryDimensions { get; set; }
			public virtual string? CategoryQuality { get; set; }
			public virtual string? CategoryTemperature { get; set; }
		}

		public class WmsLoadCarrierDTO
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual int Id { get; set; }
			public virtual int Status { get; set; }
			public virtual int ResourceLabel { get; set; }
			public virtual int CustomField1 { get; set; }
			public virtual int CustomField2 { get; set; }
			public virtual int CustomField3 { get; set; }
			public virtual int CustomLong1 { get; set; }
			public virtual int CustomLong2 { get; set; }
			public virtual int CustomLong3 { get; set; }
		}

		public class RefResourceStorageShelfDTO
		{
			public virtual int Id { get; set; }
			public virtual int StorageShelfID { get; set; }
			public virtual int ResourceID { get; set; }
		}

		public class RefOutfeedTransportOrderResourceDTO
		{
			public virtual int Id { get; set; }
			public virtual int ResourceID { get; set; }
		}

		public class StorageShelfDTO
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual int Id { get; set; }
			public virtual int ChannelID { get; set; }
			public virtual int Status { get; set; }
			public virtual int CategoryABC { get; set; }
			public virtual int HeightClass { get; set; }
			public virtual int DepthCoordinate { get; set; }
		}

		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = "Not implemented Error: Cannot perform non-inner join on subquery!")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3432")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void OuterApplyOptimizationWithOrPredicateAndAnySubquery([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			const string Admin = "Admin";

			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<PartyTask>();
			using var t2 = db.CreateLocalTable<Party>();
			using var t3 = db.CreateLocalTable<PartyAccess>();

			var query =
				from task in db.GetTable<PartyTask>()
				from party in db.GetTable<Party>()
					.Where(p => task.AdminPartyId == p.Id || db.GetTable<PartyAccess>().Any(pa => pa.PartyId == p.Id && pa.Role == Admin))
					.DefaultIfEmpty()
				select new { task.Description, party.Name };

			query.ToArray();
		}

		[Table]
		public class PartyTask
		{
			[PrimaryKey] public int     AdminPartyId { get; set; }
			[Column] public string? Description  { get; set; }
		}

		[Table]
		public class Party
		{
			[PrimaryKey] public int     Id   { get; set; }
			[Column] public string? Name { get; set; }
		}

		[Table]
		public class PartyAccess
		{
			[PrimaryKey] public int     PartyId { get; set; }
			[Column] public string? Role    { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4337")]
		public void ChannelShelfInfoProjectionSubsets([IncludeDataSources(ProviderName.SQLiteMS, ProviderName.SqlServer2019)] string context)
		{
			using var s = new DataConnection(context);

			using var channelQry                          = s.CreateLocalTable<WmsChannel>();
			using var inventoryResourceTbl                = s.CreateLocalTable<WmsInventory>();
			using var materialQry                         = s.CreateLocalTable<WmsMaterial>();
			using var resourceQry                         = s.CreateLocalTable<WmsLoadCarrier>();
			using var refResourceStorageShelfDTO          = s.CreateLocalTable<WmsResourceShelf>();
			using var aisleDTO                            = s.CreateLocalTable<WmsAisle>();
			using var refOutfeedTransportOrderResourceDTO = s.CreateLocalTable<WmsOutfeedReservation>();
			using var infeedAdvicePositionDTO             = s.CreateLocalTable<WmsInfeedPosition>();
			using var storageShelfDTO                     = s.CreateLocalTable<WmsStorageShelf>();

			var inventoryResourceQry = inventoryResourceTbl.Where(x => x.Status < 99);

			var query = from c in channelQry
						join a in aisleDTO on c.AisleID equals a.Id

						join m in materialQry on c.MaterialID equals m.Id into mn
						from m in mn.DefaultIfEmpty()

							/*
							join ss in s.GetTable<WmsStorageShelf>() on c.Id equals ss.ChannelID
							join rss in s.GetTable<WmsResourceShelf>() on ss.Id equals rss.StorageShelfID into rssn
							*/

							#region Depth 1

						join a1 in storageShelfDTO on new { Id = c.Id, Depth = 1 } equals new { Id = a1.ChannelID, Depth = a1.DepthCoordinate } into a1n
						from a1 in a1n.DefaultIfEmpty()
						join b1 in refResourceStorageShelfDTO on a1.Id equals b1.StorageShelfID into b1n
						from b1 in b1n.DefaultIfEmpty()
						join c1 in resourceQry on b1.ResourceID equals c1.Id into c1n
						from c1 in c1n.DefaultIfEmpty()

						join i1 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b1.ResourceID).Id equals i1.Id into i1n
						from i1 in i1n.DefaultIfEmpty()

						join m1 in materialQry on i1.MaterialID equals m1.Id into m1n
						from m1 in m1n.DefaultIfEmpty()

						let ir1ic = inventoryResourceQry.Count(x => x.ResourceID == c1.Id)
						let ir1lm = inventoryResourceQry.Any(x => x.ResourceID == c1.Id && x.ProductStatus > 0)

						let ror1 = refOutfeedTransportOrderResourceDTO.Any(x => x.ResourceID == c1.Id)
						let ir1mim = inventoryResourceQry.Any(x => x.ResourceID == c1.Id && (x.InfeedAdviceID == null || infeedAdvicePositionDTO.Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						#region Depth 2

						join a2 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 2 } equals new { Id = a2.ChannelID, Depth = a2.DepthCoordinate } into a2n
						from a2 in a2n.DefaultIfEmpty()
						join b2 in refResourceStorageShelfDTO on a2.Id equals b2.StorageShelfID into b2n
						from b2 in b2n.DefaultIfEmpty()
						join c2 in resourceQry on b2.ResourceID equals c2.Id into c2n
						from c2 in c2n.DefaultIfEmpty()

						join i2 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b2.ResourceID).Id equals i2.Id into i2n
						from i2 in i2n.DefaultIfEmpty()

						join m2 in materialQry on i2.MaterialID equals m2.Id into m2n
						from m2 in m2n.DefaultIfEmpty()

						let ir2ic = inventoryResourceQry.Count(x => x.ResourceID == c2.Id)
						let ir2lm = inventoryResourceQry.Any(x => x.ResourceID == c2.Id && x.ProductStatus > 0)

						let ror2 = refOutfeedTransportOrderResourceDTO.Any(x => x.ResourceID == c2.Id)
						let ir2mim = inventoryResourceQry.Any(x => x.ResourceID == c2.Id && (x.InfeedAdviceID == null || infeedAdvicePositionDTO.Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						#region Depth 3

						join a3 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 3 } equals new { Id = a3.ChannelID, Depth = a3.DepthCoordinate } into a3n
						from a3 in a3n.DefaultIfEmpty()
						join b3 in s.GetTable<WmsResourceShelf>() on a3.Id equals b3.StorageShelfID into b3n
						from b3 in b3n.DefaultIfEmpty()
						join c3 in s.GetTable<WmsLoadCarrier>() on b3.ResourceID equals c3.Id into c3n
						from c3 in c3n.DefaultIfEmpty()

						join i3 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b3.ResourceID).Id equals i3.Id into i3n
						from i3 in i3n.DefaultIfEmpty()

						join m3 in s.GetTable<WmsMaterial>() on i3.MaterialID equals m3.Id into m3n
						from m3 in m3n.DefaultIfEmpty()

						let ir3ic = inventoryResourceQry.Count(x => x.ResourceID == c3.Id)
						let ir3lm = inventoryResourceQry.Any(x => x.ResourceID == c3.Id && x.ProductStatus > 0)
						let ror3 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c3.Id)
						let ir3mim = inventoryResourceQry.Any(x => x.ResourceID == c3.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						#region Depth 4

						join a4 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 4 } equals new { Id = a4.ChannelID, Depth = a4.DepthCoordinate } into a4n
						from a4 in a4n.DefaultIfEmpty()
						join b4 in s.GetTable<WmsResourceShelf>() on a4.Id equals b4.StorageShelfID into b4n
						from b4 in b4n.DefaultIfEmpty()
						join c4 in s.GetTable<WmsLoadCarrier>() on b4.ResourceID equals c4.Id into c4n
						from c4 in c4n.DefaultIfEmpty()

						join i4 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b4.ResourceID).Id equals i4.Id into i4n
						from i4 in i4n.DefaultIfEmpty()

						join m4 in s.GetTable<WmsMaterial>() on i4.MaterialID equals m4.Id into m4n
						from m4 in m4n.DefaultIfEmpty()

						let ir4ic = inventoryResourceQry.Count(x => x.ResourceID == c4.Id)
						let ir4lm = inventoryResourceQry.Any(x => x.ResourceID == c4.Id && x.ProductStatus > 0)
						let ror4 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c4.Id)
						let ir4mim = inventoryResourceQry.Any(x => x.ResourceID == c4.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						#region Depth 5

						join a5 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 5 } equals new { Id = a5.ChannelID, Depth = a5.DepthCoordinate } into a5n
						from a5 in a5n.DefaultIfEmpty()
						join b5 in s.GetTable<WmsResourceShelf>() on a5.Id equals b5.StorageShelfID into b5n
						from b5 in b5n.DefaultIfEmpty()
						join c5 in s.GetTable<WmsLoadCarrier>() on b5.ResourceID equals c5.Id into c5n
						from c5 in c5n.DefaultIfEmpty()

						join i5 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b5.ResourceID).Id equals i5.Id into i5n
						from i5 in i5n.DefaultIfEmpty()

						join m5 in s.GetTable<WmsMaterial>() on i5.MaterialID equals m5.Id into m5n
						from m5 in m5n.DefaultIfEmpty()

						let ir5ic = inventoryResourceQry.Count(x => x.ResourceID == c5.Id)
						let ir5lm = inventoryResourceQry.Any(x => x.ResourceID == c5.Id && x.ProductStatus > 0)
						let ror5 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c5.Id)
						let ir5mim = inventoryResourceQry.Any(x => x.ResourceID == c5.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						#region Depth 6

						join a6 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 6 } equals new { Id = a6.ChannelID, Depth = a6.DepthCoordinate } into a6n
						from a6 in a6n.DefaultIfEmpty()
						join b6 in s.GetTable<WmsResourceShelf>() on a6.Id equals b6.StorageShelfID into b6n
						from b6 in b6n.DefaultIfEmpty()
						join c6 in s.GetTable<WmsLoadCarrier>() on b6.ResourceID equals c6.Id into c6n
						from c6 in c6n.DefaultIfEmpty()

						join i6 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b6.ResourceID).Id equals i6.Id into i6n
						from i6 in i6n.DefaultIfEmpty()

						join m6 in s.GetTable<WmsMaterial>() on i6.MaterialID equals m6.Id into m6n
						from m6 in m6n.DefaultIfEmpty()

						let ir6ic = inventoryResourceQry.Count(x => x.ResourceID == c6.Id)
						let ir6lm = inventoryResourceQry.Any(x => x.ResourceID == c6.Id && x.ProductStatus > 0)
						let ror6 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c6.Id)
						let ir6mim = inventoryResourceQry.Any(x => x.ResourceID == c6.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						#region Depth 7
						
						join a7 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 7 } equals new { Id = a7.ChannelID, Depth = a7.DepthCoordinate } into a7n
						from a7 in a7n.DefaultIfEmpty()
						join b7 in s.GetTable<WmsResourceShelf>() on a7.Id equals b7.StorageShelfID into b7n
						from b7 in b7n.DefaultIfEmpty()
						join c7 in s.GetTable<WmsLoadCarrier>() on b7.ResourceID equals c7.Id into c7n
						from c7 in c7n.DefaultIfEmpty()

						join i7 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b7.ResourceID).Id equals i7.Id into i7n
						from i7 in i7n.DefaultIfEmpty()

						join m7 in s.GetTable<WmsMaterial>() on i7.MaterialID equals m7.Id into m7n
						from m7 in m7n.DefaultIfEmpty()

						let ir7ic = inventoryResourceQry.Count(x => x.ResourceID == c7.Id)
						let ir7lm = inventoryResourceQry.Any(x => x.ResourceID == c7.Id && x.ProductStatus > 0)
						let ror7 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c7.Id)
						let ir7mim = inventoryResourceQry.Any(x => x.ResourceID == c7.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						#region Depth 8

						join a8 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 8 } equals new { Id = a8.ChannelID, Depth = a8.DepthCoordinate } into a8n
						from a8 in a8n.DefaultIfEmpty()
						join b8 in s.GetTable<WmsResourceShelf>() on a8.Id equals b8.StorageShelfID into b8n
						from b8 in b8n.DefaultIfEmpty()
						join c8 in s.GetTable<WmsLoadCarrier>() on b8.ResourceID equals c8.Id into c8n
						from c8 in c8n.DefaultIfEmpty()

						join i8 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b8.ResourceID).Id equals i8.Id into i8n
						from i8 in i8n.DefaultIfEmpty()

						join m8 in s.GetTable<WmsMaterial>() on i8.MaterialID equals m8.Id into m8n
						from m8 in m8n.DefaultIfEmpty()

						let ir8ic = inventoryResourceQry.Count(x => x.ResourceID == c8.Id)
						let ir8lm = inventoryResourceQry.Any(x => x.ResourceID == c8.Id && x.ProductStatus > 0)
						let ror8 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c8.Id)
						let ir8mim = inventoryResourceQry.Any(x => x.ResourceID == c8.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						#endregion

						// commented as it causes stack overflow

						//#region Depth 9

						//join a9 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 9 } equals new { Id = a9.ChannelID, Depth = a9.DepthCoordinate } into a9n
						//from a9 in a9n.DefaultIfEmpty()
						//join b9 in s.GetTable<WmsResourceShelf>() on a9.Id equals b9.StorageShelfID into b9n
						//from b9 in b9n.DefaultIfEmpty()
						//join c9 in s.GetTable<WmsLoadCarrier>() on b9.ResourceID equals c9.Id into c9n
						//from c9 in c9n.DefaultIfEmpty()

						//join i9 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b9.ResourceID).Id equals i9.Id into i9n
						//from i9 in i9n.DefaultIfEmpty()

						//join m9 in s.GetTable<WmsMaterial>() on i9.MaterialID equals m9.Id into m9n
						//from m9 in m9n.DefaultIfEmpty()

						//let ir9ic = inventoryResourceQry.Count(x => x.ResourceID == c9.Id)
						//let ir9lm = inventoryResourceQry.Any(x => x.ResourceID == c9.Id && x.ProductStatus > 0)
						//let ror9 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c9.Id)
						//let ir9mim = inventoryResourceQry.Any(x => x.ResourceID == c9.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))

						//#endregion

						//#region Depth 10

						//join a10 in s.GetTable<WmsStorageShelf>() on new { Id = c.Id, Depth = 10 } equals new { Id = a10.ChannelID, Depth = a10.DepthCoordinate } into a10n
						//from a10 in a10n.DefaultIfEmpty()
						//join b10 in s.GetTable<WmsResourceShelf>() on a10.Id equals b10.StorageShelfID into b10n
						//from b10 in b10n.DefaultIfEmpty()
						//join c10 in s.GetTable<WmsLoadCarrier>() on b10.ResourceID equals c10.Id into c10n
						//from c10 in c10n.DefaultIfEmpty()

						//join i10 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b10.ResourceID).Id equals i10.Id into i10n
						//from i10 in i10n.DefaultIfEmpty()

						//join m10 in s.GetTable<WmsMaterial>() on i10.MaterialID equals m10.Id into m10n
						//from m10 in m10n.DefaultIfEmpty()

						//let ir10ic = inventoryResourceQry.Count(x => x.ResourceID == c10.Id)
						//let ir10lm = inventoryResourceQry.Any(x => x.ResourceID == c10.Id && x.ProductStatus > 0)
						//let ror10 = s.GetTable<WmsOutfeedReservation>().Any(x => x.ResourceID == c10.Id)
						//let ir10mim = inventoryResourceQry.Any(x => x.ResourceID == c10.Id && (x.InfeedAdviceID == null || s.GetTable<WmsInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == 10)))
						
						//#endregion
						select new WmsChannelInfoCombined
						{
							Id = c.Id,
							ChannelInfo = new WmsChannelInfo
							{
								Id = c.Id,
								Channel = c,
								Aisle = new WmsAisle() { StrippedDownDTO = true, Id = a.Id, AisleNumber = a.AisleNumber, PlantID = a.PlantID, Name = a.Name },
								Material = new WmsMaterial { StrippedDownDTO = true, Id = m.Id, MaterialNumber = m.MaterialNumber, MaterialDescription_1 = m.MaterialDescription_1, MaterialDescription_2 = m.MaterialDescription_2, MaterialDescription_3 = m.MaterialDescription_3, CategoryABC = m.CategoryABC, CategoryCustoms = m.CategoryCustoms, CategoryDimensions = m.CategoryDimensions, CategoryQuality = m.CategoryQuality, CategoryTemperature = m.CategoryTemperature },
							},
							Shelf1 = ((a1 != null && a1.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a1.Id,
								LoadCarrierId = c1.Id,
								LoadCarrierResourceLabel = c1.ResourceLabel,
								LoadCarrierStatus = c1.Status,
								LoadCarrierCustomLong2 = c1.CustomLong2,
								LoadCarrierHeightClass = c1.HeightClass,
								LoadCarrierTypeId = c1.TypeID,

								MaterialId = m1.Id,
								MaterialNumber = m1.MaterialNumber,
								MaterialDescription_1 = m1.MaterialDescription_1,
								MaterialCategoryABC = m1.CategoryABC,

								StorageShelfId = a1.Id,
								StorageShelfStatus = a1.Status,
								StorageShelfName = a1.Name,
								StorageShelfHeightClass = a1.HeightClass,
								StorageShelfCategoryABC = a1.CategoryABC,
								StorageShelfAisleNumber = a1.AisleNumber,

								InventoryResourceId = i1.Id,
								InventoryResourceBatchNumber = i1.BatchNumber,
								InventoryResourceProductStatus = i1.ProductStatus,
								InventoryResourceExpiryDate = i1.ExpiryDate,
								InventoryResourceCustomDate1 = i1.CustomDate1,

								InventoryCount = ir1ic,
								ReservedForOutfeed = ror1,
								ManuallyInfeededMaterial = ir1mim
							}: null),
							Shelf2 = ((a2 != null && a2.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a2.Id,
								LoadCarrierId = c2.Id,
								LoadCarrierResourceLabel = c2.ResourceLabel,
								LoadCarrierStatus = c2.Status,
								LoadCarrierCustomLong2 = c2.CustomLong2,
								LoadCarrierHeightClass = c2.HeightClass,
								LoadCarrierTypeId = c2.TypeID,

								MaterialId = m2.Id,
								MaterialNumber = m2.MaterialNumber,
								MaterialDescription_1 = m2.MaterialDescription_1,
								MaterialCategoryABC = m2.CategoryABC,

								StorageShelfId = a2.Id,
								StorageShelfStatus = a2.Status,
								StorageShelfName = a2.Name,
								StorageShelfHeightClass = a2.HeightClass,
								StorageShelfCategoryABC = a2.CategoryABC,
								StorageShelfAisleNumber = a2.AisleNumber,

								InventoryResourceId = i2.Id,
								InventoryResourceBatchNumber = i2.BatchNumber,
								InventoryResourceProductStatus = i2.ProductStatus,
								InventoryResourceExpiryDate = i2.ExpiryDate,
								InventoryResourceCustomDate1 = i2.CustomDate1,

								InventoryCount = ir2ic,
								ReservedForOutfeed = ror2,
								ManuallyInfeededMaterial = ir2mim
							} : null),
							Shelf3 = ((a3 != null && a3.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a3.Id,
								LoadCarrierId = c3.Id,
								LoadCarrierResourceLabel = c3.ResourceLabel,
								LoadCarrierStatus = c3.Status,
								LoadCarrierCustomLong2 = c3.CustomLong2,
								LoadCarrierHeightClass = c3.HeightClass,
								LoadCarrierTypeId = c3.TypeID,

								MaterialId = m3.Id,
								MaterialNumber = m3.MaterialNumber,
								MaterialDescription_1 = m3.MaterialDescription_1,
								MaterialCategoryABC = m3.CategoryABC,

								StorageShelfId = a3.Id,
								StorageShelfStatus = a3.Status,
								StorageShelfName = a3.Name,
								StorageShelfHeightClass = a3.HeightClass,
								StorageShelfCategoryABC = a3.CategoryABC,
								StorageShelfAisleNumber = a3.AisleNumber,

								InventoryResourceId = i3.Id,
								InventoryResourceBatchNumber = i3.BatchNumber,
								InventoryResourceProductStatus = i3.ProductStatus,
								InventoryResourceExpiryDate = i3.ExpiryDate,
								InventoryResourceCustomDate1 = i3.CustomDate1,

								InventoryCount = ir3ic,
								ReservedForOutfeed = ror3,
								ManuallyInfeededMaterial = ir3mim
							} : null),
							Shelf4 = ((a4 != null && a4.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a4.Id,
								LoadCarrierId = c4.Id,
								LoadCarrierResourceLabel = c4.ResourceLabel,
								LoadCarrierStatus = c4.Status,
								LoadCarrierCustomLong2 = c4.CustomLong2,
								LoadCarrierHeightClass = c4.HeightClass,
								LoadCarrierTypeId = c4.TypeID,

								MaterialId = m4.Id,
								MaterialNumber = m4.MaterialNumber,
								MaterialDescription_1 = m4.MaterialDescription_1,
								MaterialCategoryABC = m4.CategoryABC,

								StorageShelfId = a4.Id,
								StorageShelfStatus = a4.Status,
								StorageShelfName = a4.Name,
								StorageShelfHeightClass = a4.HeightClass,
								StorageShelfCategoryABC = a4.CategoryABC,
								StorageShelfAisleNumber = a4.AisleNumber,

								InventoryResourceId = i4.Id,
								InventoryResourceBatchNumber = i4.BatchNumber,
								InventoryResourceProductStatus = i4.ProductStatus,
								InventoryResourceExpiryDate = i4.ExpiryDate,
								InventoryResourceCustomDate1 = i4.CustomDate1,

								InventoryCount = ir4ic,
								ReservedForOutfeed = ror4,
								ManuallyInfeededMaterial = ir4mim
							} : null),
							Shelf5 = ((a5 != null && a5.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a5.Id,
								LoadCarrierId = c5.Id,
								LoadCarrierResourceLabel = c5.ResourceLabel,
								LoadCarrierStatus = c5.Status,
								LoadCarrierCustomLong2 = c5.CustomLong2,
								LoadCarrierHeightClass = c5.HeightClass,
								LoadCarrierTypeId = c5.TypeID,

								MaterialId = m5.Id,
								MaterialNumber = m5.MaterialNumber,
								MaterialDescription_1 = m5.MaterialDescription_1,
								MaterialCategoryABC = m5.CategoryABC,

								StorageShelfId = a5.Id,
								StorageShelfStatus = a5.Status,
								StorageShelfName = a5.Name,
								StorageShelfHeightClass = a5.HeightClass,
								StorageShelfCategoryABC = a5.CategoryABC,
								StorageShelfAisleNumber = a5.AisleNumber,

								InventoryResourceId = i5.Id,
								InventoryResourceBatchNumber = i5.BatchNumber,
								InventoryResourceProductStatus = i5.ProductStatus,
								InventoryResourceExpiryDate = i5.ExpiryDate,
								InventoryResourceCustomDate1 = i5.CustomDate1,

								InventoryCount = ir5ic,
								ReservedForOutfeed = ror5,
								ManuallyInfeededMaterial = ir5mim
							} : null),
							Shelf6 = ((a6 != null && a6.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a6.Id,
								LoadCarrierId = c6.Id,
								LoadCarrierResourceLabel = c6.ResourceLabel,
								LoadCarrierStatus = c6.Status,
								LoadCarrierCustomLong2 = c6.CustomLong2,
								LoadCarrierHeightClass = c6.HeightClass,
								LoadCarrierTypeId = c6.TypeID,

								MaterialId = m6.Id,
								MaterialNumber = m6.MaterialNumber,
								MaterialDescription_1 = m6.MaterialDescription_1,
								MaterialCategoryABC = m6.CategoryABC,

								StorageShelfId = a6.Id,
								StorageShelfStatus = a6.Status,
								StorageShelfName = a6.Name,
								StorageShelfHeightClass = a6.HeightClass,
								StorageShelfCategoryABC = a6.CategoryABC,
								StorageShelfAisleNumber = a6.AisleNumber,

								InventoryResourceId = i6.Id,
								InventoryResourceBatchNumber = i6.BatchNumber,
								InventoryResourceProductStatus = i6.ProductStatus,
								InventoryResourceExpiryDate = i6.ExpiryDate,
								InventoryResourceCustomDate1 = i6.CustomDate1,

								InventoryCount = ir6ic,
								ReservedForOutfeed = ror6,
								ManuallyInfeededMaterial = ir6mim
							} : null),
							Shelf7 = ((a7 != null && a7.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a7.Id,
								LoadCarrierId = c7.Id,
								LoadCarrierResourceLabel = c7.ResourceLabel,
								LoadCarrierStatus = c7.Status,
								LoadCarrierCustomLong2 = c7.CustomLong2,
								LoadCarrierHeightClass = c7.HeightClass,
								LoadCarrierTypeId = c7.TypeID,

								MaterialId = m7.Id,
								MaterialNumber = m7.MaterialNumber,
								MaterialDescription_1 = m7.MaterialDescription_1,
								MaterialCategoryABC = m7.CategoryABC,

								StorageShelfId = a7.Id,
								StorageShelfStatus = a7.Status,
								StorageShelfName = a7.Name,
								StorageShelfHeightClass = a7.HeightClass,
								StorageShelfCategoryABC = a7.CategoryABC,
								StorageShelfAisleNumber = a7.AisleNumber,

								InventoryResourceId = i7.Id,
								InventoryResourceBatchNumber = i7.BatchNumber,
								InventoryResourceProductStatus = i7.ProductStatus,
								InventoryResourceExpiryDate = i7.ExpiryDate,
								InventoryResourceCustomDate1 = i7.CustomDate1,

								InventoryCount = ir7ic,
								ReservedForOutfeed = ror7,
								ManuallyInfeededMaterial = ir7mim
							} : null),
							Shelf8 = ((a8 != null && a8.Id != Guid.Empty) ? new WmsShelfInfo()
							{
								Id = a8.Id,
								LoadCarrierId = c8.Id,
								LoadCarrierResourceLabel = c8.ResourceLabel,
								LoadCarrierStatus = c8.Status,
								LoadCarrierCustomLong2 = c8.CustomLong2,
								LoadCarrierHeightClass = c8.HeightClass,
								LoadCarrierTypeId = c8.TypeID,

								MaterialId = m8.Id,
								MaterialNumber = m8.MaterialNumber,
								MaterialDescription_1 = m8.MaterialDescription_1,
								MaterialCategoryABC = m8.CategoryABC,

								StorageShelfId = a8.Id,
								StorageShelfStatus = a8.Status,
								StorageShelfName = a8.Name,
								StorageShelfHeightClass = a8.HeightClass,
								StorageShelfCategoryABC = a8.CategoryABC,
								StorageShelfAisleNumber = a8.AisleNumber,

								InventoryResourceId = i8.Id,
								InventoryResourceBatchNumber = i8.BatchNumber,
								InventoryResourceProductStatus = i8.ProductStatus,
								InventoryResourceExpiryDate = i8.ExpiryDate,
								InventoryResourceCustomDate1 = i8.CustomDate1,

								InventoryCount = ir8ic,
								ReservedForOutfeed = ror8,
								ManuallyInfeededMaterial = ir8mim
							} : null),
							//Shelf9 = ((a9 != null && a9.Id != Guid.Empty) ? new WmsShelfInfo()
							//{
							//	Id = a9.Id,
							//	LoadCarrierId = c9.Id,
							//	LoadCarrierResourceLabel = c9.ResourceLabel,
							//	LoadCarrierStatus = c9.Status,
							//	LoadCarrierCustomLong2 = c9.CustomLong2,
							//	LoadCarrierHeightClass = c9.HeightClass,
							//	LoadCarrierTypeId = c9.TypeID,

							//	MaterialId = m9.Id,
							//	MaterialNumber = m9.MaterialNumber,
							//	MaterialDescription_1 = m9.MaterialDescription_1,
							//	MaterialCategoryABC = m9.CategoryABC,

							//	StorageShelfId = a9.Id,
							//	StorageShelfStatus = a9.Status,
							//	StorageShelfName = a9.Name,
							//	StorageShelfHeightClass = a9.HeightClass,
							//	StorageShelfCategoryABC = a9.CategoryABC,
							//	StorageShelfAisleNumber = a9.AisleNumber,

							//	InventoryResourceId = i9.Id,
							//	InventoryResourceBatchNumber = i9.BatchNumber,
							//	InventoryResourceProductStatus = i9.ProductStatus,
							//	InventoryResourceExpiryDate = i9.ExpiryDate,
							//	InventoryResourceCustomDate1 = i9.CustomDate1,

							//	InventoryCount = ir9ic,
							//	ReservedForOutfeed = ror9,
							//	ManuallyInfeededMaterial = ir9mim
							//} : null),
							//Shelf10 = ((a10 != null && a10.Id != Guid.Empty) ? new WmsShelfInfo()
							//{
							//	Id = a10.Id,
							//	LoadCarrierId = c10.Id,
							//	LoadCarrierResourceLabel = c10.ResourceLabel,
							//	LoadCarrierStatus = c10.Status,
							//	LoadCarrierCustomLong2 = c10.CustomLong2,
							//	LoadCarrierHeightClass = c10.HeightClass,
							//	LoadCarrierTypeId = c10.TypeID,

							//	MaterialId = m10.Id,
							//	MaterialNumber = m10.MaterialNumber,
							//	MaterialDescription_1 = m10.MaterialDescription_1,
							//	MaterialCategoryABC = m10.CategoryABC,

							//	StorageShelfId = a10.Id,
							//	StorageShelfStatus = a10.Status,
							//	StorageShelfName = a10.Name,
							//	StorageShelfHeightClass = a10.HeightClass,
							//	StorageShelfCategoryABC = a10.CategoryABC,
							//	StorageShelfAisleNumber = a10.AisleNumber,

							//	InventoryResourceId = i10.Id,
							//	InventoryResourceBatchNumber = i10.BatchNumber,
							//	InventoryResourceProductStatus = i10.ProductStatus,
							//	InventoryResourceExpiryDate = i10.ExpiryDate,
							//	InventoryResourceCustomDate1 = i10.CustomDate1,

							//	InventoryCount = ir10ic,
							//	ReservedForOutfeed = ror10,
							//	ManuallyInfeededMaterial = ir10mim
							//} : null)
						};

			var res = query.Select(x => new WmsChannelInfoCombined() { Id = x.Id, ChannelInfo = x.ChannelInfo, Shelf1 = x.Shelf1, Shelf2 = x.Shelf2 }).ToList();
			var res2 = query.Select(x => new WmsChannelInfoCombined() { Id = x.Id, ChannelInfo = x.ChannelInfo, Shelf1 = x.Shelf1, Shelf2 = x.Shelf2, Shelf3 = x.Shelf3, Shelf4 = x.Shelf4, Shelf5 = x.Shelf5, Shelf6 = x.Shelf6, Shelf7 = x.Shelf7, Shelf8 = x.Shelf8/*, Shelf9 = x.Shelf9, Shelf10 = x.Shelf10*/ });

		}

		public class WmsAisle
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual int Id { get; set; }
			public virtual int AisleNumber { get; set; }
			public virtual int PlantID { get; set; }
			public virtual string? Name { get; set; }
		}

		public class WmsChannel
		{
			public virtual int Id { get; set; }
			public virtual int AisleID { get; set; }
			public virtual Guid MaterialID { get; set; }
		}

		public class WmsShelfInfo
		{
			public virtual Guid Id { get; set; }
			//Loadcarrier
			public virtual Guid LoadCarrierId { get; set; }
			public string? LoadCarrierResourceLabel { get; set; }
			public int LoadCarrierStatus { get; set; }
			public long? LoadCarrierCustomLong2 { get; set; }
			public int? LoadCarrierHeightClass { get; set; }
			public virtual Guid? LoadCarrierTypeId { get; set; }

			//material
			public virtual Guid MaterialId { get; set; }
			public string? MaterialNumber { get; set; }
			public string? MaterialDescription_1 { get; set; }
			public virtual string? MaterialCategoryABC { get; set; }

			//storageshelf
			public virtual Guid StorageShelfId { get; set; }
			public int StorageShelfStatus { get; set; }
			public string? StorageShelfName { get; set; }
			public int StorageShelfHeightClass { get; set; }
			public string? StorageShelfCategoryABC { get; set; }
			public int StorageShelfAisleNumber { get; set; }

			//inventoryResource
			public virtual Guid InventoryResourceId { get; set; }
			public string? InventoryResourceBatchNumber { get; set; }
			public int InventoryResourceProductStatus { get; set; }
			public DateTime? InventoryResourceExpiryDate { get; set; }
			public DateTime? InventoryResourceCustomDate1 { get; set; }

			public virtual int InventoryCount { get; set; }
			public virtual bool ReservedForOutfeed { get; set; }
			public virtual bool ManuallyInfeededMaterial { get; set; }
		}

		public class WmsChannelInfoCombined
		{
			public virtual int Id { get; set; }
			public virtual WmsChannelInfo? ChannelInfo { get; set; }
			public virtual WmsShelfInfo? Shelf1 { get; set; }
			public virtual WmsShelfInfo? Shelf2 { get; set; }
			public virtual WmsShelfInfo? Shelf3 { get; set; }
			public virtual WmsShelfInfo? Shelf4 { get; set; }
			public virtual WmsShelfInfo? Shelf5 { get; set; }
			public virtual WmsShelfInfo? Shelf6 { get; set; }
			public virtual WmsShelfInfo? Shelf7 { get; set; }
			public virtual WmsShelfInfo? Shelf8 { get; set; }
			public virtual WmsShelfInfo? Shelf9 { get; set; }
			public virtual WmsShelfInfo? Shelf10 { get; set; }
		}

		public class WmsChannelInfo
		{
			public virtual int Id { get; set; }
			public virtual WmsChannel? Channel { get; set; }
			public virtual WmsAisle? Aisle { get; set; }
			public virtual WmsMaterial? Material { get; set; }
		}

		public class WmsInfeedPosition
		{
			public virtual int Id { get; set; }
			public virtual int InfeedAdviceType { get; set; }
			public virtual WmsAisle? Aisle { get; set; }
			public virtual WmsMaterial? Material { get; set; }
		}

		public class WmsInventory
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual Guid Id { get; set; }
			public virtual int Status { get; set; }
			public virtual Guid ResourceID { get; set; }
			public virtual int ProductStatus { get; set; }
			public virtual string? BatchNumber { get; set; }
			public virtual int BundleUnit { get; set; }
			public virtual int CustomField1 { get; set; }
			public virtual int CustomField2 { get; set; }
			public virtual int CustomField3 { get; set; }
			public virtual Guid MaterialID { get; set; }
			public virtual int? InfeedAdviceID { get; set; }
			public virtual DateTime ExpiryDate { get; set; }
			public virtual DateTime CustomDate1 { get; set; }
		}

		public class WmsMaterial
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual Guid Id { get; set; }
			public virtual string? MaterialNumber { get; set; }
			public virtual string? MaterialDescription_1 { get; set; }
			public virtual string? MaterialDescription_2 { get; set; }
			public virtual string? MaterialDescription_3 { get; set; }
			public virtual string? CategoryABC { get; set; }
			public virtual string? CategoryCustoms { get; set; }
			public virtual string? CategoryDimensions { get; set; }
			public virtual string? CategoryQuality { get; set; }
			public virtual string? CategoryTemperature { get; set; }
		}

		public class WmsLoadCarrier
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual Guid Id { get; set; }
			public virtual int Status { get; set; }
			public virtual string? ResourceLabel { get; set; }
			public virtual int CustomField1 { get; set; }
			public virtual int CustomField2 { get; set; }
			public virtual int CustomField3 { get; set; }
			public virtual int CustomLong1 { get; set; }
			public virtual int CustomLong2 { get; set; }
			public virtual int CustomLong3 { get; set; }
			public int HeightClass { get; set; }
			public Guid TypeID { get; set; }
		}

		public class WmsResourceShelf
		{
			public virtual int Id { get; set; }
			public virtual Guid StorageShelfID { get; set; }
			public virtual Guid ResourceID { get; set; }
		}

		public class WmsOutfeedReservation
		{
			public virtual int Id { get; set; }
			public virtual Guid ResourceID { get; set; }
		}

		public class WmsStorageShelf
		{
			[NotColumn]
			public virtual bool StrippedDownDTO { get; set; }
			public virtual Guid Id { get; set; }
			public virtual int ChannelID { get; set; }
			public virtual string? Name { get; set; }
			public virtual int Status { get; set; }
			public virtual int AisleNumber { get; set; }
			public virtual string? CategoryABC { get; set; }
			public virtual int HeightClass { get; set; }
			public virtual int DepthCoordinate { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4394")]
		public void ChannelShelfInfoQueryGenerationTime([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using (var s = GetDataContext(context))
			using (s.CreateLocalTable<TimedAisle>())
			using (s.CreateLocalTable<TimedChannel>())
			using (s.CreateLocalTable<TimedInventory>())
			using (s.CreateLocalTable<TimedMaterial>())
			using (s.CreateLocalTable<TimedOutfeedReservation>())
			using (s.CreateLocalTable<TimedLoadCarrier>())
			using (s.CreateLocalTable<TimedStorageShelf>())
			using (s.CreateLocalTable<TimedResourceShelf>())
			using (s.CreateLocalTable<TimedInfeedPosition>())
			{
				var channelQry = s.GetTable<TimedChannel>();
				var inventoryResourceQry = s.GetTable<TimedInventory>().Where(x => x.Status < TimedInventoryStatus.Finished);
				var materialQry = s.GetTable<TimedMaterial>();
				var resourceQry = s.GetTable<TimedLoadCarrier>();

				#region query
				var query = from c in channelQry
							join a in s.GetTable<TimedAisle>() on c.AisleID equals a.Id

							join m in s.GetTable<TimedMaterial>() on c.MaterialID equals m.Id into mn
							from m in mn.DefaultIfEmpty()

							#region Depth 1

							join a1 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 1 } equals new { Id = a1.ChannelID, Depth = a1.DepthCoordinate } into a1n
							from a1 in a1n.DefaultIfEmpty()
							join b1 in s.GetTable<TimedResourceShelf>() on a1.Id equals b1.StorageShelfID into b1n
							from b1 in b1n.DefaultIfEmpty()
							join c1 in s.GetTable<TimedLoadCarrier>() on b1.ResourceID equals c1.Id into c1n
							from c1 in c1n.DefaultIfEmpty()

							join i1 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b1.ResourceID).Id equals i1.Id into i1n
							from i1 in i1n.DefaultIfEmpty()

							join m1 in s.GetTable<TimedMaterial>() on i1.MaterialID equals m1.Id into m1n
							from m1 in m1n.DefaultIfEmpty()

							let ir1ic = inventoryResourceQry.Count(x => x.ResourceID == c1.Id)
							let ir1lm = inventoryResourceQry.Any(x => x.ResourceID == c1.Id && x.ProductStatus > 0)

							let ror1 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c1.Id)
							let ir1mim = inventoryResourceQry.Any(x => x.ResourceID == c1.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

							#region Depth 2

							join a2 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 2 } equals new { Id = a2.ChannelID, Depth = a2.DepthCoordinate } into a2n
							from a2 in a2n.DefaultIfEmpty()
							join b2 in s.GetTable<TimedResourceShelf>() on a2.Id equals b2.StorageShelfID into b2n
							from b2 in b2n.DefaultIfEmpty()
							join c2 in s.GetTable<TimedLoadCarrier>() on b2.ResourceID equals c2.Id into c2n
							from c2 in c2n.DefaultIfEmpty()

							join i2 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b2.ResourceID).Id equals i2.Id into i2n
							from i2 in i2n.DefaultIfEmpty()

							join m2 in s.GetTable<TimedMaterial>() on i2.MaterialID equals m2.Id into m2n
							from m2 in m2n.DefaultIfEmpty()

							let ir2ic = inventoryResourceQry.Count(x => x.ResourceID == c2.Id)
							let ir2lm = inventoryResourceQry.Any(x => x.ResourceID == c2.Id && x.ProductStatus > 0)

							let ror2 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c2.Id)
							let ir2mim = inventoryResourceQry.Any(x => x.ResourceID == c2.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

							#region Depth 3

							join a3 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 3 } equals new { Id = a3.ChannelID, Depth = a3.DepthCoordinate } into a3n
							from a3 in a3n.DefaultIfEmpty()
							join b3 in s.GetTable<TimedResourceShelf>() on a3.Id equals b3.StorageShelfID into b3n
							from b3 in b3n.DefaultIfEmpty()
							join c3 in s.GetTable<TimedLoadCarrier>() on b3.ResourceID equals c3.Id into c3n
							from c3 in c3n.DefaultIfEmpty()

							join i3 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b3.ResourceID).Id equals i3.Id into i3n
							from i3 in i3n.DefaultIfEmpty()

							join m3 in s.GetTable<TimedMaterial>() on i3.MaterialID equals m3.Id into m3n
							from m3 in m3n.DefaultIfEmpty()

							let ir3ic = inventoryResourceQry.Count(x => x.ResourceID == c3.Id)
							let ir3lm = inventoryResourceQry.Any(x => x.ResourceID == c3.Id && x.ProductStatus > 0)
							let ror3 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c3.Id)
							let ir3mim = inventoryResourceQry.Any(x => x.ResourceID == c3.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

							#region Depth 4

							join a4 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 4 } equals new { Id = a4.ChannelID, Depth = a4.DepthCoordinate } into a4n
							from a4 in a4n.DefaultIfEmpty()
							join b4 in s.GetTable<TimedResourceShelf>() on a4.Id equals b4.StorageShelfID into b4n
							from b4 in b4n.DefaultIfEmpty()
							join c4 in s.GetTable<TimedLoadCarrier>() on b4.ResourceID equals c4.Id into c4n
							from c4 in c4n.DefaultIfEmpty()

							join i4 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b4.ResourceID).Id equals i4.Id into i4n
							from i4 in i4n.DefaultIfEmpty()

							join m4 in s.GetTable<TimedMaterial>() on i4.MaterialID equals m4.Id into m4n
							from m4 in m4n.DefaultIfEmpty()

							let ir4ic = inventoryResourceQry.Count(x => x.ResourceID == c4.Id)
							let ir4lm = inventoryResourceQry.Any(x => x.ResourceID == c4.Id && x.ProductStatus > 0)
							let ror4 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c4.Id)
							let ir4mim = inventoryResourceQry.Any(x => x.ResourceID == c4.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

							#region Depth 5

							join a5 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 5 } equals new { Id = a5.ChannelID, Depth = a5.DepthCoordinate } into a5n
							from a5 in a5n.DefaultIfEmpty()
							join b5 in s.GetTable<TimedResourceShelf>() on a5.Id equals b5.StorageShelfID into b5n
							from b5 in b5n.DefaultIfEmpty()
							join c5 in s.GetTable<TimedLoadCarrier>() on b5.ResourceID equals c5.Id into c5n
							from c5 in c5n.DefaultIfEmpty()

							join i5 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b5.ResourceID).Id equals i5.Id into i5n
							from i5 in i5n.DefaultIfEmpty()

							join m5 in s.GetTable<TimedMaterial>() on i5.MaterialID equals m5.Id into m5n
							from m5 in m5n.DefaultIfEmpty()

							let ir5ic = inventoryResourceQry.Count(x => x.ResourceID == c5.Id)
							let ir5lm = inventoryResourceQry.Any(x => x.ResourceID == c5.Id && x.ProductStatus > 0)
							let ror5 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c5.Id)
							let ir5mim = inventoryResourceQry.Any(x => x.ResourceID == c5.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

							#region Depth 6

							join a6 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 6 } equals new { Id = a6.ChannelID, Depth = a6.DepthCoordinate } into a6n
							from a6 in a6n.DefaultIfEmpty()
							join b6 in s.GetTable<TimedResourceShelf>() on a6.Id equals b6.StorageShelfID into b6n
							from b6 in b6n.DefaultIfEmpty()
							join c6 in s.GetTable<TimedLoadCarrier>() on b6.ResourceID equals c6.Id into c6n
							from c6 in c6n.DefaultIfEmpty()

							join i6 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b6.ResourceID).Id equals i6.Id into i6n
							from i6 in i6n.DefaultIfEmpty()

							join m6 in s.GetTable<TimedMaterial>() on i6.MaterialID equals m6.Id into m6n
							from m6 in m6n.DefaultIfEmpty()

							let ir6ic = inventoryResourceQry.Count(x => x.ResourceID == c6.Id)
							let ir6lm = inventoryResourceQry.Any(x => x.ResourceID == c6.Id && x.ProductStatus > 0)
							let ror6 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c6.Id)
							let ir6mim = inventoryResourceQry.Any(x => x.ResourceID == c6.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

							#region Depth 7
							
							join a7 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 7 } equals new { Id = a7.ChannelID, Depth = a7.DepthCoordinate } into a7n
							from a7 in a7n.DefaultIfEmpty()
							join b7 in s.GetTable<TimedResourceShelf>() on a7.Id equals b7.StorageShelfID into b7n
							from b7 in b7n.DefaultIfEmpty()
							join c7 in s.GetTable<TimedLoadCarrier>() on b7.ResourceID equals c7.Id into c7n
							from c7 in c7n.DefaultIfEmpty()

							join i7 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b7.ResourceID).Id equals i7.Id into i7n
							from i7 in i7n.DefaultIfEmpty()

							join m7 in s.GetTable<TimedMaterial>() on i7.MaterialID equals m7.Id into m7n
							from m7 in m7n.DefaultIfEmpty()

							let ir7ic = inventoryResourceQry.Count(x => x.ResourceID == c7.Id)
							let ir7lm = inventoryResourceQry.Any(x => x.ResourceID == c7.Id && x.ProductStatus > 0)
							let ror7 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c7.Id)
							let ir7mim = inventoryResourceQry.Any(x => x.ResourceID == c7.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

							#region Depth 8

							join a8 in s.GetTable<TimedStorageShelf>() on new { Id = c.Id, Depth = 8 } equals new { Id = a8.ChannelID, Depth = a8.DepthCoordinate } into a8n
							from a8 in a8n.DefaultIfEmpty()
							join b8 in s.GetTable<TimedResourceShelf>() on a8.Id equals b8.StorageShelfID into b8n
							from b8 in b8n.DefaultIfEmpty()
							join c8 in s.GetTable<TimedLoadCarrier>() on b8.ResourceID equals c8.Id into c8n
							from c8 in c8n.DefaultIfEmpty()

							join i8 in inventoryResourceQry on inventoryResourceQry.First(dto => dto.ResourceID == b8.ResourceID).Id equals i8.Id into i8n
							from i8 in i8n.DefaultIfEmpty()

							join m8 in s.GetTable<TimedMaterial>() on i8.MaterialID equals m8.Id into m8n
							from m8 in m8n.DefaultIfEmpty()

							let ir8ic = inventoryResourceQry.Count(x => x.ResourceID == c8.Id)
							let ir8lm = inventoryResourceQry.Any(x => x.ResourceID == c8.Id && x.ProductStatus > 0)
							let ror8 = s.GetTable<TimedOutfeedReservation>().Any(x => x.ResourceID == c8.Id)
							let ir8mim = inventoryResourceQry.Any(x => x.ResourceID == c8.Id && (x.InfeedAdviceID == null || s.GetTable<TimedInfeedPosition>().Any(y => y.Id == x.InfeedAdviceID && y.InfeedAdviceType == TimedInfeedAdviceType.ManualGenerated)))

							#endregion

						   
							#endregion

							select new TimedChannelInfoCombined
							{
								Id = c.Id,
								ChannelInfo = new TimedChannelInfo
								{
									Id = c.Id,
									Channel = c,
									Aisle = new TimedAisle() { StrippedDownDTO = true, Id = a.Id, AisleNumber = a.AisleNumber, PlantID = a.PlantID, Name = a.Name },
									Material = new TimedMaterial { StrippedDownDTO = true, Id = m.Id, MaterialNumber = m.MaterialNumber, MaterialDescription_1 = m.MaterialDescription_1, MaterialDescription_2 = m.MaterialDescription_2, MaterialDescription_3 = m.MaterialDescription_3, CategoryABC = m.CategoryABC, CategoryCustoms = m.CategoryCustoms, CategoryDimensions = m.CategoryDimensions, CategoryQuality = m.CategoryQuality, CategoryTemperature = m.CategoryTemperature },
								},
								Shelf1 = ((a1 != null && a1.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a1.Id,
									LoadCarrierId = c1.Id,
									LoadCarrierResourceLabel = c1.ResourceLabel,
									LoadCarrierStatus = c1.Status,
									LoadCarrierCustomLong2 = c1.CustomLong2,
									LoadCarrierHeightClass = c1.HeightClass,
									LoadCarrierTypeId = c1.TypeID,

									MaterialId = m1.Id,
									MaterialNumber = m1.MaterialNumber,
									MaterialDescription_1 = m1.MaterialDescription_1,
									MaterialCategoryABC = m1.CategoryABC,

									StorageShelfId = a1.Id,
									StorageShelfStatus = a1.Status,
									StorageShelfName = a1.Name,
									StorageShelfHeightClass = a1.HeightClass,
									StorageShelfCategoryABC = a1.CategoryABC,
									StorageShelfAisleNumber = a1.AisleNumber,

									InventoryResourceId = i1.Id,
									InventoryResourceBatchNumber = i1.BatchNumber,
									InventoryResourceProductStatus = i1.ProductStatus,
									InventoryResourceExpiryDate = i1.ExpiryDate,
									InventoryResourceCustomDate1 = i1.CustomDate1,

									InventoryCount = ir1ic,
									ReservedForOutfeed = ror1,
									ManuallyInfeededMaterial = ir1mim
								}: null),
								Shelf2 = ((a2 != null && a2.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a2.Id,
									LoadCarrierId = c2.Id,
									LoadCarrierResourceLabel = c2.ResourceLabel,
									LoadCarrierStatus = c2.Status,
									LoadCarrierCustomLong2 = c2.CustomLong2,
									LoadCarrierHeightClass = c2.HeightClass,
									LoadCarrierTypeId = c2.TypeID,

									MaterialId = m2.Id,
									MaterialNumber = m2.MaterialNumber,
									MaterialDescription_1 = m2.MaterialDescription_1,
									MaterialCategoryABC = m2.CategoryABC,

									StorageShelfId = a2.Id,
									StorageShelfStatus = a2.Status,
									StorageShelfName = a2.Name,
									StorageShelfHeightClass = a2.HeightClass,
									StorageShelfCategoryABC = a2.CategoryABC,
									StorageShelfAisleNumber = a2.AisleNumber,

									InventoryResourceId = i2.Id,
									InventoryResourceBatchNumber = i2.BatchNumber,
									InventoryResourceProductStatus = i2.ProductStatus,
									InventoryResourceExpiryDate = i2.ExpiryDate,
									InventoryResourceCustomDate1 = i2.CustomDate1,

									InventoryCount = ir2ic,
									ReservedForOutfeed = ror2,
									ManuallyInfeededMaterial = ir2mim
								} : null),
								Shelf3 = ((a3 != null && a3.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a3.Id,
									LoadCarrierId = c3.Id,
									LoadCarrierResourceLabel = c3.ResourceLabel,
									LoadCarrierStatus = c3.Status,
									LoadCarrierCustomLong2 = c3.CustomLong2,
									LoadCarrierHeightClass = c3.HeightClass,
									LoadCarrierTypeId = c3.TypeID,

									MaterialId = m3.Id,
									MaterialNumber = m3.MaterialNumber,
									MaterialDescription_1 = m3.MaterialDescription_1,
									MaterialCategoryABC = m3.CategoryABC,

									StorageShelfId = a3.Id,
									StorageShelfStatus = a3.Status,
									StorageShelfName = a3.Name,
									StorageShelfHeightClass = a3.HeightClass,
									StorageShelfCategoryABC = a3.CategoryABC,
									StorageShelfAisleNumber = a3.AisleNumber,

									InventoryResourceId = i3.Id,
									InventoryResourceBatchNumber = i3.BatchNumber,
									InventoryResourceProductStatus = i3.ProductStatus,
									InventoryResourceExpiryDate = i3.ExpiryDate,
									InventoryResourceCustomDate1 = i3.CustomDate1,

									InventoryCount = ir3ic,
									ReservedForOutfeed = ror3,
									ManuallyInfeededMaterial = ir3mim
								} : null),
								Shelf4 = ((a4 != null && a4.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a4.Id,
									LoadCarrierId = c4.Id,
									LoadCarrierResourceLabel = c4.ResourceLabel,
									LoadCarrierStatus = c4.Status,
									LoadCarrierCustomLong2 = c4.CustomLong2,
									LoadCarrierHeightClass = c4.HeightClass,
									LoadCarrierTypeId = c4.TypeID,

									MaterialId = m4.Id,
									MaterialNumber = m4.MaterialNumber,
									MaterialDescription_1 = m4.MaterialDescription_1,
									MaterialCategoryABC = m4.CategoryABC,

									StorageShelfId = a4.Id,
									StorageShelfStatus = a4.Status,
									StorageShelfName = a4.Name,
									StorageShelfHeightClass = a4.HeightClass,
									StorageShelfCategoryABC = a4.CategoryABC,
									StorageShelfAisleNumber = a4.AisleNumber,

									InventoryResourceId = i4.Id,
									InventoryResourceBatchNumber = i4.BatchNumber,
									InventoryResourceProductStatus = i4.ProductStatus,
									InventoryResourceExpiryDate = i4.ExpiryDate,
									InventoryResourceCustomDate1 = i4.CustomDate1,

									InventoryCount = ir4ic,
									ReservedForOutfeed = ror4,
									ManuallyInfeededMaterial = ir4mim
								} : null),
								Shelf5 = ((a5 != null && a5.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a5.Id,
									LoadCarrierId = c5.Id,
									LoadCarrierResourceLabel = c5.ResourceLabel,
									LoadCarrierStatus = c5.Status,
									LoadCarrierCustomLong2 = c5.CustomLong2,
									LoadCarrierHeightClass = c5.HeightClass,
									LoadCarrierTypeId = c5.TypeID,

									MaterialId = m5.Id,
									MaterialNumber = m5.MaterialNumber,
									MaterialDescription_1 = m5.MaterialDescription_1,
									MaterialCategoryABC = m5.CategoryABC,

									StorageShelfId = a5.Id,
									StorageShelfStatus = a5.Status,
									StorageShelfName = a5.Name,
									StorageShelfHeightClass = a5.HeightClass,
									StorageShelfCategoryABC = a5.CategoryABC,
									StorageShelfAisleNumber = a5.AisleNumber,

									InventoryResourceId = i5.Id,
									InventoryResourceBatchNumber = i5.BatchNumber,
									InventoryResourceProductStatus = i5.ProductStatus,
									InventoryResourceExpiryDate = i5.ExpiryDate,
									InventoryResourceCustomDate1 = i5.CustomDate1,

									InventoryCount = ir5ic,
									ReservedForOutfeed = ror5,
									ManuallyInfeededMaterial = ir5mim
								} : null),
								Shelf6 = ((a6 != null && a6.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a6.Id,
									LoadCarrierId = c6.Id,
									LoadCarrierResourceLabel = c6.ResourceLabel,
									LoadCarrierStatus = c6.Status,
									LoadCarrierCustomLong2 = c6.CustomLong2,
									LoadCarrierHeightClass = c6.HeightClass,
									LoadCarrierTypeId = c6.TypeID,

									MaterialId = m6.Id,
									MaterialNumber = m6.MaterialNumber,
									MaterialDescription_1 = m6.MaterialDescription_1,
									MaterialCategoryABC = m6.CategoryABC,

									StorageShelfId = a6.Id,
									StorageShelfStatus = a6.Status,
									StorageShelfName = a6.Name,
									StorageShelfHeightClass = a6.HeightClass,
									StorageShelfCategoryABC = a6.CategoryABC,
									StorageShelfAisleNumber = a6.AisleNumber,

									InventoryResourceId = i6.Id,
									InventoryResourceBatchNumber = i6.BatchNumber,
									InventoryResourceProductStatus = i6.ProductStatus,
									InventoryResourceExpiryDate = i6.ExpiryDate,
									InventoryResourceCustomDate1 = i6.CustomDate1,

									InventoryCount = ir6ic,
									ReservedForOutfeed = ror6,
									ManuallyInfeededMaterial = ir6mim
								} : null),
								Shelf7 = ((a7 != null && a7.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a7.Id,
									LoadCarrierId = c7.Id,
									LoadCarrierResourceLabel = c7.ResourceLabel,
									LoadCarrierStatus = c7.Status,
									LoadCarrierCustomLong2 = c7.CustomLong2,
									LoadCarrierHeightClass = c7.HeightClass,
									LoadCarrierTypeId = c7.TypeID,

									MaterialId = m7.Id,
									MaterialNumber = m7.MaterialNumber,
									MaterialDescription_1 = m7.MaterialDescription_1,
									MaterialCategoryABC = m7.CategoryABC,

									StorageShelfId = a7.Id,
									StorageShelfStatus = a7.Status,
									StorageShelfName = a7.Name,
									StorageShelfHeightClass = a7.HeightClass,
									StorageShelfCategoryABC = a7.CategoryABC,
									StorageShelfAisleNumber = a7.AisleNumber,

									InventoryResourceId = i7.Id,
									InventoryResourceBatchNumber = i7.BatchNumber,
									InventoryResourceProductStatus = i7.ProductStatus,
									InventoryResourceExpiryDate = i7.ExpiryDate,
									InventoryResourceCustomDate1 = i7.CustomDate1,

									InventoryCount = ir7ic,
									ReservedForOutfeed = ror7,
									ManuallyInfeededMaterial = ir7mim
								} : null),
								Shelf8 = ((a8 != null && a8.Id != Guid.Empty) ? new TimedShelfInfo()
								{
									Id = a8.Id,
									LoadCarrierId = c8.Id,
									LoadCarrierResourceLabel = c8.ResourceLabel,
									LoadCarrierStatus = c8.Status,
									LoadCarrierCustomLong2 = c8.CustomLong2,
									LoadCarrierHeightClass = c8.HeightClass,
									LoadCarrierTypeId = c8.TypeID,

									MaterialId = m8.Id,
									MaterialNumber = m8.MaterialNumber,
									MaterialDescription_1 = m8.MaterialDescription_1,
									MaterialCategoryABC = m8.CategoryABC,

									StorageShelfId = a8.Id,
									StorageShelfStatus = a8.Status,
									StorageShelfName = a8.Name,
									StorageShelfHeightClass = a8.HeightClass,
									StorageShelfCategoryABC = a8.CategoryABC,
									StorageShelfAisleNumber = a8.AisleNumber,

									InventoryResourceId = i8.Id,
									InventoryResourceBatchNumber = i8.BatchNumber,
									InventoryResourceProductStatus = i8.ProductStatus,
									InventoryResourceExpiryDate = i8.ExpiryDate,
									InventoryResourceCustomDate1 = i8.CustomDate1,

									InventoryCount = ir8ic,
									ReservedForOutfeed = ror8,
									ManuallyInfeededMaterial = ir8mim
								} : null),
							};

				var i = new QueryStartedInterceptor();
				s.AddInterceptor(i);
				var sw = Stopwatch.StartNew();
				var sw2 = Stopwatch.StartNew();
				i.Action = () => sw.Stop();
				var res = query.Select(x => new TimedChannelInfoCombined() { Id = x.Id, ChannelInfo = x.ChannelInfo, Shelf1 = x.Shelf1 }).ToList();
				var gt1 = sw2.ElapsedMilliseconds;
				var t1 = sw.ElapsedMilliseconds;

				sw = Stopwatch.StartNew();
				sw2 = Stopwatch.StartNew();
				i.Action = () => sw.Stop();
				var res8 = query.Select(x => new TimedChannelInfoCombined() { Id = x.Id, ChannelInfo = x.ChannelInfo, Shelf1 = x.Shelf1, Shelf2 = x.Shelf2, Shelf3 = x.Shelf3, Shelf4 = x.Shelf4, Shelf5 = x.Shelf5, Shelf6 = x.Shelf6, Shelf7 = x.Shelf7, Shelf8 = x.Shelf8 }).ToList();
				var gt8 = sw2.ElapsedMilliseconds;
				var t8 = sw.ElapsedMilliseconds;
			}
		}

		[Table]
		public class TimedAisle
		{
			[Column] public int Id { get; set; }
			[Column] public int AisleNumber { get; set; }
			[Column] public int PlantID { get; set; }
			[Column] public string? Name { get; set; }
			[Column] public bool StrippedDownDTO { get; set; }
		}

		[Table]
		public class TimedChannel
		{
			[Column] public int Id { get; set; }

			[Column] public int AisleID { get; set; }

			[Column] public int MaterialID { get; set; }
		}

		public enum TimedInventoryStatus
		{
			Finished
		}

		[Table]
		public class TimedInventory
		{
			[Column] public int Id { get; set; }
			[Column] public int? InfeedAdviceID { get; set; }
			[Column] public int Quantity { get; set; }
			[Column] public int ResourceID { get; set; }
			[Column] public int MaterialID { get; set; }
			[Column] public int ProductStatus { get; set; }
			[Column] public string? BatchNumber { get; set; }
			[Column] public DateTime? ExpiryDate { get; set; }
			[Column] public DateTime? CustomDate1 { get; set; }
			[Column] public TimedInventoryStatus Status { get; set; }
		}

		[Table]
		public class TimedMaterial
		{
			[Column] public int Id { get; set; }
			[Column] public int MaterialNumber { get; set; }
			[Column] public bool StrippedDownDTO { get; set; }
			[Column] public string? MaterialDescription_1 { get; set; }
			[Column] public string? MaterialDescription_2 { get; set; }
			[Column] public string? MaterialDescription_3 { get; set; }
			[Column] public string? CategoryABC { get; set; }
			[Column] public string? CategoryCustoms { get; set; }
			[Column] public string? CategoryDimensions { get; set; }
			[Column] public string? CategoryQuality { get; set; }
			[Column] public string? CategoryTemperature { get; set; }
		}

		[Table]
		public class TimedOutfeedReservation
		{
			[Column] public int Id { get; set; }

			[Column] public int ResourceID { get; set; }
		}

		[Table]
		public class TimedLoadCarrier
		{
			[Column] public int Id { get; set; }
			[Column] public string? ResourceLabel { get; set; }
			[Column] public int Status { get; set; }
			[Column] public long CustomLong2 { get; set; }
			[Column] public int HeightClass { get; set; }
			[Column] public int TypeID { get; set; }
		}

		[Table]
		public class TimedStorageShelf
		{
			[Column] public Guid Id { get; set; }
			[Column] public int ChannelID { get; set; }
			[Column] public int DepthCoordinate { get; set; }
			[Column] public int Status { get; set; }
			[Column] public string? Name { get; set; }
			[Column] public int HeightClass { get; set; }
			[Column] public string? CategoryABC { get; set; }
			[Column] public int AisleNumber { get; set; }
		}

		[Table]
		public class TimedResourceShelf
		{
			[Column] public int Id { get; set; }

			[Column] public Guid StorageShelfID { get; set; }

			[Column] public int ResourceID { get; set; }
		}

		public enum TimedInfeedAdviceType
		{
			ManualGenerated
		}

		[Table]
		public class TimedInfeedPosition
		{
			[Column] public int Id { get; set; }

			[Column] public int Nr { get; set; }

			[Column] public TimedInfeedAdviceType InfeedAdviceType { get; set; }
		}

		public class TimedChannelInfo
		{
			public int Id { get; set; }
			public TimedChannel? Channel { get; set; }
			public TimedAisle? Aisle { get; set; }
			public TimedMaterial? Material { get; set; }
		}

		public class TimedShelfInfo
		{
			public Guid Id { get; set; }
			public int LoadCarrierId { get; set; }
			public string? LoadCarrierResourceLabel { get; set; }
			public int LoadCarrierStatus { get; set; }
			public long LoadCarrierCustomLong2 { get; set; }
			public int LoadCarrierHeightClass { get; set; }
			public int LoadCarrierTypeId { get; set; }
			public int MaterialId { get; set; }
			public int MaterialNumber { get; set; }
			public string? MaterialDescription_1 { get; set; }
			public string? MaterialCategoryABC { get; set; }
			public Guid StorageShelfId { get; set; }
			public int StorageShelfStatus { get; set; }
			public string? StorageShelfName { get; set; }
			public int StorageShelfHeightClass { get; set; }
			public string? StorageShelfCategoryABC { get; set; }
			public int StorageShelfAisleNumber { get; set; }
			public int InventoryResourceId { get; set; }
			public string? InventoryResourceBatchNumber { get; set; }
			public int InventoryResourceProductStatus { get; set; }
			public DateTime? InventoryResourceExpiryDate { get; set; }
			public DateTime? InventoryResourceCustomDate1 { get; set; }
			public int InventoryCount { get; set; }
			public bool ReservedForOutfeed { get; set; }
			public bool ManuallyInfeededMaterial { get; set; }
		}

		public class TimedChannelInfoCombined
		{
			public int Id { get; set; }
			public TimedChannelInfo? ChannelInfo { get; set; }
			public TimedShelfInfo? Shelf1 { get; set; }
			public TimedShelfInfo? Shelf2 { get; set; }
			public TimedShelfInfo? Shelf3 { get; set; }
			public TimedShelfInfo? Shelf4 { get; set; }
			public TimedShelfInfo? Shelf5 { get; set; }
			public TimedShelfInfo? Shelf6 { get; set; }
			public TimedShelfInfo? Shelf7 { get; set; }
			public TimedShelfInfo? Shelf8 { get; set; }
		}

		class QueryStartedInterceptor : LinqToDB.Interceptors.CommandInterceptor
		{
			public Action? Action { get; set; }

			public override Option<DbDataReader> ExecuteReader(CommandEventData eventData, DbCommand command, CommandBehavior commandBehavior, Option<DbDataReader> result)
			{
				Action?.Invoke();
				return base.ExecuteReader(eventData, command, commandBehavior, result);
			}
		}
	}
}
