using System.Collections.Generic;
using System.Linq;

using LinqToDB;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class SelectManyTests : TestBase
	{
		[Test]
		public void Basic1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => Child),
				db.Parent.SelectMany(p => db.Child));
		}

		[Test]
		public void Basic1_1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => Child.SelectMany(t => GrandChild)),
				db.Parent.SelectMany(p => db.Child.SelectMany(t => db.GrandChild)));
		}

		[Test]
		public void Basic2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => Child.Select(_ => _.ParentID + 1)),
				db.Parent.SelectMany(p => db.Child.Select(_ => _.ParentID + 1)));
		}

		[Test]
		public void Basic3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => Child.Select(_ => _.ParentID + 1).Where(_ => _ > 1)),
				db.Parent.SelectMany(p => db.Child.Select(_ => _.ParentID + 1).Where(_ => _ > 1)));
		}

		[Test]
		public void Basic4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => Child.Select(_ => _.ParentID + 1).Where(_ => p.ParentID == _)),
				db.Parent.SelectMany(p => db.Child.Select(_ => _.ParentID + 1).Where(_ => p.ParentID == _)));
		}

		[Test]
		public void Basic5([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Child.SelectMany(t => t.Parent!.GrandChildren),
				db.Child.SelectMany(t => t.Parent!.GrandChildren));
		}

		[Test]
		public void Basic6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => p.Children.Select(_ => _.ParentID + 1).Where(_ => _ > 1)),
				db.Parent.SelectMany(p => p.Children.Select(_ => _.ParentID + 1).Where(_ => _ > 1)));
		}

		[Test]
		public void Basic61([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => p.Children.Select(_ => _.ParentID + 1).Where(_ => _ > 1 || _ > 2)).Where(_ => _ > 0 || _ > 3),
				db.Parent.SelectMany(p => p.Children.Select(_ => _.ParentID + 1).Where(_ => _ > 1 || _ > 2)).Where(_ => _ > 0 || _ > 3));
		}

		[Test]
		public void Basic62([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => p.Children.Select(_ => _.ParentID + p.ParentID).Where(_ => _ > 1)),
				db.Parent.SelectMany(p => p.Children.Select(_ => _.ParentID + p.ParentID).Where(_ => _ > 1)));
		}

		[Test]
		public void Basic7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => p.Children),
				db.Parent.SelectMany(p => p.Children));
		}

		[Test]
		public void Basic8([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => p.Children.SelectMany(t => t.GrandChildren)),
				db.Parent.SelectMany(p => p.Children.SelectMany(t => t.GrandChildren)));
		}

		[Test]
		public void Basic9([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => p.Children.SelectMany(t => p.GrandChildren)),
				db.Parent.SelectMany(p => p.Children.SelectMany(t => p.GrandChildren)));
		}

		[Test]
		public void Basic10([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Child.GroupBy(o => o.ParentID2).SelectMany(g => g.Select(o => o.Parent)),
				db.Child.GroupBy(o => o.ParentID2).SelectMany(g => g.Select(o => o.Parent)));
		}

		[Test]
		public void Basic11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Child
					.GroupBy(o => o.ParentID2)
					.SelectMany(g => g.Select(o => o.ParentID)),
				db.Child
					.GroupBy(o => o.ParentID2)
					.SelectMany(g => db.Child.Where(o => o.ParentID2 == g.Key).Select(o => o.ParentID)));
		}

		[Test]
		public void Test1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = db.Person.Select(p => p);

			TestJohn(db.Person
				.SelectMany(p1 => q, (p1, p2) => new { p1, p2 })
				.Where(t => t.p1.ID == t.p2.ID && t.p1.ID == 1)
				.Select(t => new Person { ID = t.p1.ID, FirstName = t.p2.FirstName }));
		}

		[Test]
		public void Test11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(db.Person
				.SelectMany(p1 => db.Person.Select(p => p), (p1, p2) => new { p1, p2 })
				.Where(t => t.p1.ID == t.p2.ID && t.p1.ID == 1)
				.Select(t => new Person { ID = t.p1.ID, FirstName = t.p2.FirstName }));
		}

		[Test]
		public void Test21([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in from p in db.Person select new { ID1 = p.ID, p.LastName }
				from p2 in from p in db.Person select new { ID2 = p.ID, p.FirstName }
				from p3 in from p in db.Person select new { ID3 = p.ID, p.LastName }
				where p1.ID1 == p2.ID2 && p1.LastName == p3.LastName && p1.ID1 == 1
				select new Person { ID = p1.ID1, FirstName = p2.FirstName, LastName = p3.LastName });
		}

		[Test]
		public void Test22([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in from p in db.Person select p
				from p2 in from p in db.Person select p
				from p3 in from p in db.Person select p
				where p1.ID == p2.ID && p1.LastName == p3.LastName && p1.ID == 1
				select new Person { ID = p1.ID, FirstName = p2.FirstName, LastName = p3.LastName });
		}

		[Test]
		public void Test31([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p in
					from p in
						from p in db.Person
						where p.ID == 1
						select new { p, ID = p.ID + 1 }
					where p.ID == 2
					select new { p, ID = p.ID + 1 }
				where p.ID == 3
				select p.p.p);
		}

		[Test]
		public void Test32([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in
						from p in
							from p in db.Person
							where p.ID == 1
							select new { p, ID = p.ID + 1 }
						where p.ID == 2
						select new { p, ID = p.ID + 1 }
					where p.ID == 3
					select new { p.p.p };

			var list = q.ToList();

			Assert.That(list, Has.Count.EqualTo(1));

			var person = list[0].p;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(person.ID, Is.EqualTo(1));
				Assert.That(person.FirstName, Is.EqualTo("John"));
			}
		}

		[Test]
		public void SubQuery1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var id = 1;
			var q  = from p in db.Person where p.ID == id select p;

			TestJohn(
				from p1 in db.Person
				from p2 in q
				where p1.ID == p2.ID
				select new Person { ID = p1.ID, FirstName = p2.FirstName });
		}

		private void SubQuery2(ITestDataContext db)
		{
			var q1 = from p in db.Person where p.ID == 1 || p.ID == 2 select p;
			var q2 = from p in db.Person where !(p.ID == 2) select p;

			var q =
				from p1 in q1
				from p2 in q2
				where p1.ID == p2.ID
				select new Person { ID = p1.ID, FirstName = p2.FirstName };

			foreach (var person in q)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(person.ID, Is.EqualTo(1));
					Assert.That(person.FirstName, Is.EqualTo("John"));
				}
			}
		}

		[Test]
		public void SubQuery2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			SubQuery2(db);
			SubQuery2(db);
		}

		IQueryable<Person> GetPersonQuery(ITestDataContext db, int id)
		{
			return from p in db.Person where p.ID == id select new Person { ID = p.ID + 1, FirstName = p.FirstName };
		}

		[Test]
		public void SubQuery3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = GetPersonQuery(db, 1);

			TestJohn(
				from p1 in db.Person
				from p2 in q
				where p1.ID == p2.ID - 1
				select new Person { ID = p1.ID, FirstName = p2.FirstName });
		}

		[Test]
		public void OneParam1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(db.Person.SelectMany(p => db.Person).Where(t => t.ID == 1).Select(t => t));
		}

		[Test]
		public void OneParam2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.SelectMany(p => p.Children).Where(t => t.ParentID == 1).Select(t => t),
				db.Parent.SelectMany(p => p.Children).Where(t => t.ParentID == 1).Select(t => t));
		}

		[Test]
		public void OneParam3([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Child.SelectMany(p => p.Parent!.GrandChildren).Where(t => t.ParentID == 1).Select(t => t),
				db.Child.SelectMany(p => p.Parent!.GrandChildren).Where(t => t.ParentID == 1).Select(t => t));
		}

		[Test]
		public void ScalarQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in db.Person
				from p2 in (from p in db.Person select p.ID)
				where p1.ID == p2
				select new Person { ID = p2, FirstName = p1.FirstName });
		}

		[Test]
		public void SelectManyLeftJoin1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				(from p in db.Parent
				 from c in p.Children.Select(o => new { o.ChildID, p.ParentID }).DefaultIfEmpty()
				 select new { p.Value1, o = c }).AsEnumerable().Count(), Is.EqualTo((from p in Parent
																					 from c in p.Children.Select(o => new { o.ChildID, p.ParentID }).DefaultIfEmpty()
																					 select new { p.Value1, o = c }).Count()));
		}

		[Test]
		public void SelectManyLeftJoin2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				from ch in (from c in Child where p.ParentID == c.ParentID select c).DefaultIfEmpty()
				select ch,
				from p in db.Parent
				from ch in (from c in db.Child where p.ParentID == c.ParentID select c).DefaultIfEmpty()
				select ch);
		}

		[Test]
		public void SelectManyLeftJoin3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				from ch in Child.DefaultIfEmpty()
				where p.ParentID == ch.ParentID
				select ch
				,
				from p in db.Parent
				from ch in db.Child.DefaultIfEmpty()
				where p.ParentID == ch.ParentID
				select ch);
		}

		[Test]
		public void SelectManyLeftJoin4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				from ch in (from c in Child where p.ParentID == c.ParentID select c).DefaultIfEmpty()
				select new { p.ParentID, ch }
				,
				from p in db.Parent
				from ch in (from c in db.Child where p.ParentID == c.ParentID select c).DefaultIfEmpty()
				select new { p.ParentID, ch });
		}

		[Test]
		public void SelectManyLeftJoinCount([DataSources] string context)
		{
			var expected =
				from p in Parent
				from c in p.Children.Select(o => new { o.ChildID, p.ParentID }).DefaultIfEmpty()
				select new { p.Value1, o = c };

			using var db = GetDataContext(context);
			Assert.That(
				(from p in db.Parent
				 from c in p.Children.Select(o => new { o.ChildID, p.ParentID }).DefaultIfEmpty()
				 select new { p.Value1, n = c.ChildID + 1, o = c }).Count(), Is.EqualTo(expected.Count()));
		}

		// every Child has a Parent, so a FULL and a RIGHT join of the two give the same rows
		List<(int ParentID, int? ChildID, int? OtherID)> ExpectedSelectManyOverOuterJoin()
		{
			var matched =
				from c in Child
				join o in Parent on c.ParentID equals o.ParentID
				select (ChildID: (int?)c.ChildID, OtherID: (int?)o.ParentID);

			var childless =
				from o in Parent
				where !Child.Any(c => c.ParentID == o.ParentID)
				select (ChildID: (int?)null, OtherID: (int?)o.ParentID);

			var joined = matched
				.Concat(childless)
				.ToList();

			var expected =
				from p in Parent
				from r in joined
				select (p.ParentID, r.ChildID, r.OtherID);

			return expected.ToList();
		}

		// Native Access, SQL CE, MySQL and Sybase have no FULL OUTER JOIN
		[ActiveIssue(6895, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage  = "is missing{0}(1, , 5){1}is missing{2}[(0, , 5)]",
			Details       = "120 rows instead of 126: the parent without children comes once, with ParentID 0, instead of once per outer row. Measured on every local provider of these families; their other versions and clients are not measured. DB2 and YDB return the right rows")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6895")]
		public void SelectManyOverFullJoinQuery([DataSources(
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var joined = db.Child
				.FullJoin(
					db.Parent,
					(c, o) => o.ParentID == c.ParentID,
					(c, o) => new
					{
						ChildID = (int?)c.ChildID,
						OtherID = (int?)o.ParentID,
					});

			var query =
				from p in db.Parent
				from r in joined
				select new
				{
					p.ParentID,
					r.ChildID,
					r.OtherID,
				};

			var actual = query
				.ToList()
				.Select(r => (r.ParentID, r.ChildID, r.OtherID))
				.ToList();

			actual.ShouldBe(ExpectedSelectManyOverOuterJoin(), ignoreOrder: true);
		}

		[ActiveIssue(6895, Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase],
			ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage  = "is missing{0}(1, , 5){1}is missing{2}[(0, , 5)]",
			Details       = "120 rows instead of 126: the parent without children comes once, with ParentID 0, instead of once per outer row. Measured on every local provider of these families; their other versions and clients are not measured. DB2 and YDB return the right rows")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6895")]
		public void SelectManyOverRightJoinQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var joined = db.Child
				.RightJoin(
					db.Parent,
					(c, o) => o.ParentID == c.ParentID,
					(c, o) => new
					{
						ChildID = (int?)c.ChildID,
						OtherID = (int?)o.ParentID,
					});

			var query =
				from p in db.Parent
				from r in joined
				select new
				{
					p.ParentID,
					r.ChildID,
					r.OtherID,
				};

			var actual = query
				.ToList()
				.Select(r => (r.ParentID, r.ChildID, r.OtherID))
				.ToList();

			actual.ShouldBe(ExpectedSelectManyOverOuterJoin(), ignoreOrder: true);
		}

		[Test]
		public void TestJoin1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in
					from p in Parent
					from g in p.GrandChildren
					join c in Child on g.ChildID equals c.ChildID
					join t in Types on c.ParentID equals t.ID
					select c
				join t in Person on p.ParentID equals t.ID
				select p,
				from p in
					from p in db.Parent
					from g in p.GrandChildren
					join c in db.Child on g.ChildID equals c.ChildID
					join t in db.Types on c.ParentID equals t.ID
					select c
				join t in db.Person on p.ParentID equals t.ID
				select p);
		}

		[Test]
		public void Test3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				(from p in db.Parent
				 from g in p.GrandChildren
				 from t in db.Person
				 let c = g.Child
				 select c).Count(), Is.EqualTo((from p in Parent
												from g in p.GrandChildren
												from t in Person
												let c = g.Child
												select c).Count()));
		}

		[Test]
		public void Test4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				(from p in db.Parent
				 from g in p.GrandChildren
				 join c in db.Child on g.ChildID equals c.ChildID
				 join t in db.Types on c.ParentID equals t.ID
				 select c).Count(), Is.EqualTo((from p in Parent
												from g in p.GrandChildren
												join c in Child on g.ChildID equals c.ChildID
												join t in Types on c.ParentID equals t.ID
												select c).Count()));
		}

		[Test]
		public void Test5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q3 =
					from p in db.Parent
					from g in db.GrandChild
					from c in db.Parent2
					select g.Child;

			q3.ToList();
		}

		[Test]
		public void Test6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q3 =
					from p in db.Parent
					from g in db.GrandChild
					from c in db.Parent2
					let r = g.Child
					select g.Child;

			q3.ToList();
		}

		[Test]
		public void Test7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in db.Parent
				from g in p.GrandChildren
				from c in db.Parent2
				let r = g.Child
				where p.ParentID == g.ParentID
				select r
				,
				from p in db.Parent
				from g in p.GrandChildren
				from c in db.Parent2
				let r = g.Child
				where p.ParentID == g.ParentID
				select r);
		}

		[Test]
		public void Test8([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q2 =
					from p in
						from p in db.Parent
						join c in db.GrandChild on p.ParentID equals c.ParentID
						select p
					from g in p.GrandChildren
					from c in db.Parent2
					let r = g.Child
					where
						p.ParentID == g.ParentID
					select r;

			q2.ToList();
		}

		[Test]
		public void Test81([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q2 =
					from p in
						from p in db.Parent
						join c in db.GrandChild on p.ParentID equals c.ParentID
						select p
					from g in p.GrandChildren
					//from c in db.Parent2
					let r = g.Child
					where
						p.ParentID == g.ParentID
					select r;

			q2.ToList();
		}

		[Test]
		public void Test9([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q1 = db.Types.Where(_ => _.ID > 1).Where(_ => _.ID > 2);

			var q2 =
					from p in db.Parent
					join c in db.GrandChild on p.ParentID equals c.ParentID
					join t in q1            on c.ParentID equals t.ID
					where p.ParentID == 1
					select p;

			q2 = q2.Distinct().OrderBy(_ => _.ParentID);

			var q3 =
					from p in q2
					from g in p.GrandChildren
					from c in db.Parent2
					let r = g.Child
					where
						p.ParentID == g.ParentID && g.ParentID == c.ParentID
					select r;

			q3 = q3.Where(_ => _.ChildID == 1);

			q3.ToList();
		}

		[Test]
		public void Test91([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q2 =
					from p in db.Parent
					join c in db.GrandChild on p.ParentID equals c.ParentID
					where p.ParentID == 1
					select p;

			q2 = q2.Distinct();

			var q3 =
					from p in q2
					from g in p.GrandChildren
					let r = g.Child
					where
						p.ParentID == g.ParentID
					select r;

			q3.ToList();
		}

		/////[Test]
		//public void Test92([DataSources] string context)
		//{
		//	using (var db = GetDataContext(context))
		//		AreEqual(
		//			db.Parent
		//				.SelectMany(c => c.Children, (c, p) => new { c, p, })
		//				.Select(_ => new { _.c, p = new Child { ParentID = _.c.ParentID, ChildID = _.p.ChildID } })
		//				.SelectMany(ch => ch.p.GrandChildren, (ch, t) => new { t, ch }),
		//			db.Parent
		//				.SelectMany(c => c.Children, (c, p) => new { c, p, })
		//				.Select(_ => new { _.c, p = new Child { ParentID = _.c.ParentID, ChildID = _.p.ChildID } })
		//				.SelectMany(ch => ch.p.GrandChildren, (ch, t) => new { t, ch }));
		//}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/157")]
		public void ManyLeftJoinsProjectedToEntities([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
				from e in db.Employee
				from bind in db.Employee.Where(j => e.ReportsTo == j.EmployeeID).DefaultIfEmpty()
				from bind1 in db.Order.Where(j => e.EmployeeID == j.EmployeeID).DefaultIfEmpty()
				from bind2 in db.OrderDetail.Where(j => bind1!.OrderID == j.OrderID).DefaultIfEmpty()
				from bind3 in db.EmployeeTerritory.Where(j => e.EmployeeID == j.EmployeeID).DefaultIfEmpty()
				from bind4 in db.Territory.Where(j => bind3!.TerritoryID == j.TerritoryID).DefaultIfEmpty()
				from bind5 in db.Region.Where(j => bind4!.RegionID == j.RegionID).DefaultIfEmpty()
				where e.EmployeeID == 5
				select new Northwind.Employee
				{
//					Employee2         = e.Employee2,
					Order = new Northwind.Order
					{
						OrderID      = bind1!.OrderID,
						EmployeeID   = bind1.EmployeeID,
						OrderDate    = bind1.OrderDate,
						RequiredDate = bind1.RequiredDate,
						ShippedDate  = bind1.ShippedDate,
						ShipVia      = bind1.ShipVia,
						Freight      = bind1.Freight,
						Shipper      = bind1.Shipper,
						Employee     = bind1.Employee,
						Customer     = bind1.Customer,
						OrderDetail  = bind2
					},
					EmployeeID        = e.EmployeeID,
					BirthDate         = e.BirthDate,
					HireDate          = e.HireDate,
					ReportsTo         = e.ReportsTo,
					ReportsToEmployee = bind,
					EmployeeTerritory = new Northwind.EmployeeTerritory
					{
						EmployeeID = bind3!.EmployeeID,
						Employee   = bind3.Employee,
						Territory  = new Northwind.Territory
						{
							EmployeeTerritory = bind4!.EmployeeTerritory,
							RegionID          = bind4.RegionID,
							Region            = bind5
						}
					}
				};

			q.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/157")]
		public void ManyLeftJoinsProjectedToAnonymousTypes([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
				from e in db.Employee
				from bind in db.Employee.Where(j => e.ReportsTo == j.EmployeeID).DefaultIfEmpty()
				from bind1 in db.Order.Where(j => e.EmployeeID == j.EmployeeID).DefaultIfEmpty()
				from bind2 in db.OrderDetail.Where(j => bind1!.OrderID == j.OrderID).DefaultIfEmpty()
				from bind3 in db.EmployeeTerritory.Where(j => e.EmployeeID == j.EmployeeID).DefaultIfEmpty()
				from bind4 in db.Territory.Where(j => bind3!.TerritoryID == j.TerritoryID).DefaultIfEmpty()
				from bind5 in db.Region.Where(j => bind4!.RegionID == j.RegionID).DefaultIfEmpty()
				where e.EmployeeID == 5
				select new
				{
//					Employee2         = e.Employee2,
					Order = new
					{
						OrderID      = bind1!.OrderID,
						EmployeeID   = bind1.EmployeeID,
						OrderDate    = bind1.OrderDate,
						RequiredDate = bind1.RequiredDate,
						ShippedDate  = bind1.ShippedDate,
						ShipVia      = bind1.ShipVia,
						Freight      = bind1.Freight,
						Shipper      = bind1.Shipper,
						Employee     = bind1.Employee,
						Customer     = bind1.Customer,
						OrderDetail  = bind2
					},
					EmployeeID        = e.EmployeeID,
					BirthDate         = e.BirthDate,
					HireDate          = e.HireDate,
					ReportsTo         = e.ReportsTo,
					ReportsToEmployee = bind,
					EmployeeTerritory = new
					{
						EmployeeID = bind3!.EmployeeID,
						Employee   = bind3.Employee,
						Territory  = new
						{
							EmployeeTerritory = bind4!.EmployeeTerritory,
							RegionID          = bind4.RegionID,
							Region            = bind5
						}
					}
				};

			q.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/569")]
		public void CrossJoinWithFilteredDefaultIfEmpty([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = from patient in db.Patient
						 from person in db.Person
						 from doctor in db.Doctor
						.Where(x => x.PersonID == person.ID && x.PersonID == patient.PersonID)
						.DefaultIfEmpty()
						 where person.FirstName.StartsWith("J")
						 orderby patient.PersonID, person.FirstName, doctor.Taxonomy
						 select new
						 {
							 PersonId  = patient.PersonID,
							 FirstName = person.FirstName,
							 Taxonomy  = doctor.Taxonomy
						 };

			var expected = from patient in Patient
						   from person in Person
						   from doctor in Doctor
						.Where(x => x.PersonID == person.ID && x.PersonID == patient.PersonID)
						.DefaultIfEmpty()
						   where person.FirstName.StartsWith("J")
						   orderby patient.PersonID, person.FirstName, doctor != null ? doctor.Taxonomy : null
						   select new
						   {
							   PersonId  = patient.PersonID,
							   FirstName = person.FirstName,
							   Taxonomy  = doctor != null ? doctor.Taxonomy : null
						   };

			AreEqual(expected, result);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/569")]
		public void CrossJoinWithAssociationDefaultIfEmpty([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result =
					from parent     in db.Parent
					from child      in db.Child
					from grandChild in child.GrandChildren.DefaultIfEmpty()
					select new
					{
						parent    .ParentID,
						child     .ChildID,
						grandChild.GrandChildID
					};

			var expected =
					from parent     in Parent
					from child      in Child
					from grandChild in child.GrandChildren.DefaultIfEmpty()
					select new
					{
						parent     .ParentID,
						child      .ChildID,
						grandChild?.GrandChildID
					};

			AreEqual(expected, result);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/569")]
		public void TripleCrossJoinOrdered([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected = from p  in Person
						   from pt in Patient
						   from d  in Doctor
						   orderby p.ID, pt.PersonID, d.Taxonomy
						   select new
						   {
							   p. ID,
							   pt.PersonID,
							   d. Taxonomy
						   };

			var result   = from p  in db.Person
						   from pt in db.Patient
						   from d  in db.Doctor
						   orderby p.ID, pt.PersonID, d.Taxonomy
						   select new
						   {
							   p. ID,
							   pt.PersonID,
							   d. Taxonomy
						   };

			AreEqual(expected, result);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/569")]
		public void CrossJoinWithSubqueryOnRight([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var sq =
					from parent     in db.Parent
					from child      in db.Child
					from grandChild in child.GrandChildren.DefaultIfEmpty()
					select new
					{
						parent    .ParentID,
						child     .ChildID,
						grandChild.GrandChildID
					};

			var q =
					from parent in db.Parent
					from s in sq
					select new
					{
						parent,
						s
					};

			var rsq =
					from parent     in Parent
					from child      in Child
					from grandChild in child.GrandChildren.DefaultIfEmpty()
					select new
					{
						parent    .ParentID,
						child     .ChildID,
						GrandChildID = grandChild != null ? grandChild.GrandChildID : null
					};

			var rq =
					from parent in Parent
					from s in rsq
					select new
					{
						parent,
						s
					};

			Assert.That(q.Count(), Is.EqualTo(rq.Count()));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/569")]
		public void CrossJoinWithSubqueryOnLeft([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var sq =
					from parent     in db.Parent
					from child      in db.Child
					from grandChild in child.GrandChildren.DefaultIfEmpty()
					select new
					{
						parent    .ParentID,
						child     .ChildID,
						grandChild.GrandChildID
					};

			var q =
					from s in sq
					from parent in db.Parent
					select new
					{
						parent,
						s
					};

			var rsq =
					from parent     in Parent
					from child      in Child
					from grandChild in child.GrandChildren.DefaultIfEmpty()
					select new
					{
						parent    .ParentID,
						child     .ChildID,
						GrandChildID = grandChild != null ? grandChild.GrandChildID : null
					};

			var rq =
					from s in rsq
					from parent in Parent
					select new
					{
						parent,
						s
					};

			Assert.That(q.Count(), Is.EqualTo(rq.Count()));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/737")]
		public void IdenticalQueriesFromDifferentClosureTypes([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var one = new ClosureQueryOne(db).Query().ToArray();
			var two = new ClosureQueryTwo(db).Query().ToArray();
		}

		sealed class ClosureQueryOne
		{
			readonly IDataContext _db;

			public ClosureQueryOne(IDataContext db)
			{
				_db = db;
			}

			public IQueryable<Person> Query()
				=> _db.GetTable<Person>().SelectMany(x => _db.GetTable<Person>().Where(y => false), (x, y) => x);
		}

		sealed class ClosureQueryTwo
		{
			readonly IDataContext _db;

			public ClosureQueryTwo(IDataContext db)
			{
				_db = db;
			}

			public IQueryable<Person> Query()
				=> _db.GetTable<Person>().SelectMany(x => _db.GetTable<Person>().Where(y => false), (x, y) => x);
		}
	}
}
