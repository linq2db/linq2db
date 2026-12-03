using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Remote;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

// ReSharper disable ReturnValueOfPureMethodIsNotUsed

namespace Tests.Linq
{
	[TestFixture]
	public class OrderByTests : TestBase
	{
		[Test]
		public void OrderBy1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from ch in Child
					orderby ch.ParentID descending, ch.ChildID ascending
					select ch;

			var result =
					from ch in db.Child
					orderby ch.ParentID descending, ch.ChildID ascending
					select ch;

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBy2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from ch in Child
					orderby ch.ParentID descending, ch.ChildID ascending
					select ch;

			var result =
					from ch in db.Child
					orderby ch.ParentID descending, ch.ChildID ascending
					select ch;

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBy3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from ch in
						from ch in Child
						orderby ch.ParentID descending
						select ch
					orderby ch.ParentID descending , ch.ChildID
					select ch;

			var result =
					from ch in
						from ch in db.Child
						orderby ch.ParentID descending
						select ch
					orderby ch.ParentID descending , ch.ChildID
					select ch;

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBy4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from ch in
						from ch in Child
						orderby ch.ParentID descending
						select ch
					orderby ch.ParentID descending, ch.ChildID, ch.ParentID + 1 descending
					select ch;

			var result =
					from ch in
						from ch in db.Child
						orderby ch.ParentID descending
						select ch
					orderby ch.ParentID descending, ch.ChildID, ch.ParentID + 1 descending
					select ch;

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBy5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from ch in Child
					orderby ch.ChildID % 2, ch.ChildID
					select ch;

			var result =
					from ch in db.Child
					orderby ch.ChildID % 2, ch.ChildID
					select ch;

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void ConditionOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from ch in Child
					orderby ch.ParentID > 0 && ch.ChildID != ch.ParentID descending, ch.ChildID
					select ch;

			var result =
					from ch in db.Child
					orderby ch.ParentID > 0 && ch.ChildID != ch.ParentID descending, ch.ChildID
					select ch;

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBy6([DataSources(false)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var q =
					from person in db.Person
					join patient in db.Patient on person.ID equals patient.PersonID into g
					from patient in g.DefaultIfEmpty()
					orderby person.MiddleName // if comment this line then "Diagnosis" is not selected.
					select new { person.ID, PatientID = patient != null ? (int?)patient.PersonID : null };

			q.ToList();

			Assert.That(db.LastQuery!, Does.Not.Contain("Diagnosis"), "Why do we select Patient.Diagnosis??");
		}

		[Test]
		public void OrderBy7([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseConcatenateOrderBy(true));

			var expected =
					from ch in Child
					orderby ch.ChildID % 2, ch.ChildID
					select ch;

			var qry =
					from ch in db.Child
					orderby ch.ChildID % 2
					select new { ch };

			var result = qry.OrderBy(x => x.ch.ChildID).Select(x => x.ch);

			AreSame(expected, result);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void OrderByConcatenatedThroughGroupJoin([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseConcatenateOrderBy(true));

			var expected =
					from ch in Child
					orderby ch.ParentID, ch.ChildID descending
					select new
					{
						ch.ParentID,
						ch.ChildID,
						Cnt = Parent.Count(p => p.ParentID == ch.ParentID),
					};

			// The first ordering is placed before the GroupJoin; the later one must be appended to it.
			var qry =
					from ch in db.Child.OrderBy(x => x.ParentID)
					join p in db.Parent on ch.ParentID equals p.ParentID into ps
					select new
					{
						ch.ParentID,
						ch.ChildID,
						Cnt = ps.Count(),
					};

			var result = qry.OrderByDescending(x => x.ChildID);

			AreSame(expected, result);
		}

		[Test]
		public void OrderBy8([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected =
					from ch in Child
					orderby ch.ChildID%2, ch.ChildID
					select ch;

			var qry =
					from ch in db.Child
					orderby ch.ChildID%2
					select new {ch};

			var result = qry.ThenOrBy(x => x.ch.ChildID).Select(x => x.ch);

			AreEqual(expected, result);
		}

		[Test]
		public void OrderBy9([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected =
					from ch in Child
					orderby ch.ChildID%2, ch.ChildID descending
					select ch;

			var qry =
					from ch in db.Child
					orderby ch.ChildID%2 descending
					select new {ch};

			var result = qry.ThenOrByDescending(x => x.ch.ChildID).Select(x => x.ch);

			AreEqual(expected, result);
		}

		[Test]
		public void OrderBy10([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected =
					(from ch in Child
					 orderby ch.ChildID%2
					 select ch).ThenByDescending(ch => ch.ChildID);

			var qry =
					from ch in db.Child
					orderby ch.ChildID%2
					select new {ch};

			var result = qry.ThenOrByDescending(x => x.ch.ChildID).Select(x => x.ch);

			AreEqual(expected, result);
		}

		[Test]
		public void OrderBy11([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected =
					(from ch in Child
					 orderby ch.ChildID%2
					 select ch).ThenByDescending(ch => ch.ChildID);

			var qry =
					from ch in db.Child
					orderby ch.ChildID%2
					select ch;

			var result = qry.ThenOrByDescending(x => x.ChildID).Select(x => x);

			AreEqual(expected, result);
		}

		[Test]
		public void OrderBy12([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected =
					from ch in Child
					orderby ch.ChildID%2 descending
					select ch;

			var qry =
					from ch in db.Child
					select ch;

			var result = qry.ThenOrByDescending(x => x.ChildID%2);

			AreEqual(expected, result);
		}

		[Test]
		public void OrderBySelf1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected = from p in    Parent orderby p select p;
			var result   = from p in db.Parent orderby p select p;
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBySelf2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected = from p in    Parent1 orderby p select p;
			var result   = from p in db.Parent1 orderby p select p;
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBySelectMany1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent.OrderBy(p => p.ParentID)
					from c in Child. OrderBy(c => c.ChildID)
					where p == c.Parent
					select new { p.ParentID, c.ChildID };

			var result =
					from p in db.Parent.OrderBy(p => p.ParentID)
					from c in db.Child. OrderBy(c => c.ChildID)
					where p == c.Parent
					select new { p.ParentID, c.ChildID };

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBySelectMany2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent1.OrderBy(p => p.ParentID)
					from c in Child.  OrderBy(c => c.ChildID)
					where p.ParentID == c.Parent1!.ParentID
					select new { p.ParentID, c.ChildID };

			var result =
					from p in db.Parent1.OrderBy(p => p.ParentID)
					from c in db.Child.  OrderBy(c => c.ChildID)
					where p == c.Parent1
					select new { p.ParentID, c.ChildID };

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void OrderBySelectMany3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent.OrderBy(p => p.ParentID)
					from c in Child. OrderBy(c => c.ChildID)
					where c.Parent == p
					select new { p.ParentID, c.ChildID };

			var result =
					from p in db.Parent.OrderBy(p => p.ParentID)
					from c in db.Child. OrderBy(c => c.ChildID)
					where c.Parent == p
					select new { p.ParentID, c.ChildID };

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void OrderByContinuous([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var firstOrder =
					from p in db.Parent
					orderby (p.Children.Count)
					select p;

			var secondOrder =
					from p in firstOrder
					join pp in db.Parent on p.Value1 equals pp.Value1
					orderby pp.ParentID
					select p;

			secondOrder.ToArray();

			var selectQuery = secondOrder.GetSelectQuery();
			Assert.That(selectQuery.OrderBy.Items, Has.Count.EqualTo(2));
			var field = QueryHelper.GetUnderlyingField(selectQuery.OrderBy.Items[0].Expression);
			Assert.That(field, Is.Not.Null);
			Assert.That(field!.Name, Is.EqualTo("ParentID"));
		}

		[Test]
		public void OrderByContinuousDuplicates([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var firstOrder =
					from p in db.Parent
					orderby p.ParentID
					select p;

			var secondOrder =
					from p in firstOrder
					join pp in db.Parent on p.ParentID equals pp.ParentID
					orderby p.ParentID descending
					select p;

			secondOrder.ToArray();

			var selectQuery = secondOrder.GetSelectQuery();
			Assert.That(selectQuery.OrderBy.Items, Has.Count.EqualTo(1));
			Assert.That(selectQuery.OrderBy.Items[0].IsDescending, Is.True);
			var field = QueryHelper.GetUnderlyingField(selectQuery.OrderBy.Items[0].Expression);
			Assert.That(field, Is.Not.Null);
			Assert.That(field!.Name, Is.EqualTo("ParentID"));
		}

		[Test]
		public void OrderAscDesc([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =    Parent.OrderBy(p => p.ParentID).OrderByDescending(p => p.ParentID);
			var result   = db.Parent.OrderBy(p => p.ParentID).OrderByDescending(p => p.ParentID);
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void Count1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Parent.OrderBy(p => p.ParentID).Count(), Is.EqualTo(Parent.OrderBy(p => p.ParentID).Count()));
		}

		[Test]
		public void Count2([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Parent.OrderBy(p => p.ParentID).Take(3).Count(), Is.EqualTo(Parent.OrderBy(p => p.ParentID).Take(3).Count()));
		}

		[Test]
		public void OrderByAndGroupByConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var qry =
					from ch in db.Child
					orderby ch.ChildID
					select ch;

			var query =
					from ch in qry
					group ch by 1 into g
					select new
					{
						Count = g.Count(),
						Expr  = 1 + g.Min(c => c.ChildID),
						Max   = g.Max(c => c.ChildID),
					};

			query = query.Take(1);

			AssertQuery(query);
		}

		[Test]
		public void Min1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Parent.OrderBy(p => p.ParentID).Min(p => p.ParentID), Is.EqualTo(Parent.OrderBy(p => p.ParentID).Min(p => p.ParentID)));
		}

		[Test]
		public void Min2([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Parent.OrderBy(p => p.ParentID).Take(3).Min(p => p.ParentID), Is.EqualTo(Parent.OrderBy(p => p.ParentID).Take(3).Min(p => p.ParentID)));
		}

		[Test]
		public void Min3([DataSources(TestProvName.AllSybase, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			// OrderBy(Value1).Take(3) has a tie at Value1=1 (ParentID 1 and 7), so the surviving 3rd row -
			// and thus Min(ParentID) - is 1 or 2 depending on how the provider breaks the tie; both are valid.
			Assert.That(
				db.Parent.OrderBy(p => p.Value1).Take(3).Min(p => p.ParentID), Is.EqualTo(1).Or.EqualTo(2));
		}

		[Test]
		public void Distinct([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from p in Parent
				 join c in Child on p.ParentID equals c.ParentID
				 join g in GrandChild on c.ChildID equals g.ChildID
				 select p).Distinct().OrderBy(p => p.ParentID)
				,
				(from p in db.Parent
				 join c in db.Child on p.ParentID equals c.ParentID
				 join g in db.GrandChild on c.ChildID equals g.ChildID
				 select p).Distinct().OrderBy(p => p.ParentID));
		}

		[Test]
		public void Take([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					(from p in db.Parent
					 join c in db.Child on p.ParentID equals c.ParentID
					 join g in db.GrandChild on c.ChildID equals g.ChildID
					 select p).Take(3).OrderBy(p => p.ParentID);

			Assert.That(q.AsEnumerable().Count(), Is.EqualTo(3));
		}

		[Test]
		public void OrderByConstant([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var param = 2;
			var query =
					from ch in db.Child
					orderby "1" descending, param - 2
					select ch;

			query.ToArray();

			Assert.That(db.LastQuery, Does.Not.Contain("ORDER BY"));
		}

		[Test]
		public void OrderByConstant2([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var param = 2;
			var query =
					from ch in db.Child
					orderby Sql.ToNullable((int)Sql.Abs(1)!) descending, Sql.ToNullable((int)Sql.Abs(param + 1)!)
					select ch;

			query.ToArray();

			Assert.That(db.LastQuery, Does.Not.Contain("ORDER BY"));
		}

		[Test]
		public void OrderByIndex([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var query =
					from p in db.ComplexPerson
					where p.ID.In(1, 3)
					orderby Sql.Ordinal(p.Name.LastName) descending, p.Name.FirstName descending
					select new
					{
						p.ID,
						p.Name.LastName
					};

			query.ToArray();

			db.LastQuery!.ShouldContain("2 DESC");
		}

		[Test]
		public void OrderByIndexOptimization([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values] bool withIndex)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var query =
					from p in db.ComplexPerson
					where p.ID.In(1, 3)
					select new
					{
						p.ID,
						CuttedName = p.Name.LastName.Substring(0, 3)
					} into s
					orderby withIndex ? Sql.Ordinal(s.CuttedName) : s.CuttedName descending
					select new
					{
						s.ID,
						s.CuttedName
					};

			query.ToArray();

			var selectQuery = query.GetSelectQuery();

			var firstSource = selectQuery.From.Tables[0].Source;

			if (withIndex)
			{
				firstSource.ShouldBeOfType<SqlTable>();
			}
			else
			{
				firstSource.ShouldBeOfType<SelectQuery>();
			}
		}

		[Test]
		public void OrderByIndexInExpr([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var query =
					from p in db.ComplexPerson
					where Sql.Ordinal(p.Name.LastName) == "Some"
					select new
					{
						p.ID,
						p.Name.LastName
					};

			var act = () => query.ToArray();
			act
				.ShouldThrow<LinqToDBException>()
				.Message.ShouldBe("The LINQ expression 'Sql.Ordinal<string>(p.Name.LastName)' could not be converted to SQL.");
		}

		[Test]
		public void OrderByImmutableSubquery([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var param = 2;

			var query =
					from ch in db.Child
					orderby Sql.ToNullable((int)Sql.Abs(1)!) descending, Sql.ToNullable((int)Sql.Abs(param + 1)!)
					select new { ch.ChildID, ch.ParentID, OrderElement = (int?)param };

			query.AsSubQuery().OrderBy(c => c.OrderElement).ToArray();

			Assert.That(db.LastQuery, Does.Not.Contain("ORDER BY"));
		}

		[Test]
		public void OrderByUnionImmutable([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var param = 2;

			var query1 =
					from ch in db.Child
					orderby Sql.ToNullable((int)Sql.Abs(1)!) descending, Sql.ToNullable((int)Sql.Abs(param)!)
					select new { ch.ChildID, ch.ParentID, OrderElement = Sql.ToNullable((int)Sql.Abs(1)!) };

			var query2 =
					from ch in db.Child
					orderby "1" descending, param
					select new { ch.ChildID, ch.ParentID, OrderElement = (int?)param };

			var result = query1.Concat(query2).OrderBy(c => c.OrderElement)
					.ToArray();

			Assert.That(db.LastQuery, Does.Contain("ORDER BY"));
		}

		[Test]
		public void OrderByInConcat([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query1 =
					db.Child.OrderBy(c => c.ChildID).Concat(db.Child.OrderByDescending(c => c.ChildID));
			var query2 =
					db.Child.Concat(db.Child.OrderByDescending(c => c.ChildID));

			var query3 = query1.OrderBy(_ => _.ChildID);

			query1.ToArray();
			query2.ToArray();
			query3.ToArray();
		}

		[Test]
		public void OrderByContains([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var ids = new int[]{ 1, 3 };
			db.Person.OrderBy(_ => ids.Contains(_.ID)).ToList();
		}

		[Test]
		public void OrderByContainsSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var ids = new int[]{ 1, 3 };
			db.Person.Select(_ => new { _.ID, _.LastName, flag = ids.Contains(_.ID) }).OrderBy(_ => _.flag).ToList();
		}

		[Test]
		public void OrderByBoolean([DataSources] string context, [Values] bool offlineBool)
		{
			using var db = GetDataContext(context);
			var query = db.Person
					.OrderBy(i => offlineBool && i.FirstName.Length > 1)
					.ThenBy(i => !offlineBool && i.FirstName.Length > 4);

			AssertQuery(query);
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextAllowedForOtherKind, SqlTextKind.Fragment, Partial = true)]
		public void EnableConstantExpressionInOrderByTest([DataSources(TestProvName.AllYdb, ProviderName.SqlCe)] string context, [Values] bool enableConstantExpressionInOrderBy)
		{
			using var db  = GetDataContext(context, o => o.UseEnableConstantExpressionInOrderBy(enableConstantExpressionInOrderBy));

			var q =
			(
				from p in db.Person
				where p.ID.In(1, 3)
				orderby 1, p.LastName
				select new
				{
					p.ID,
					p.LastName
				}
			)
			.ToList();

			Assert.That(q[0].ID, Is.EqualTo(enableConstantExpressionInOrderBy ? 1 : 3));
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextAllowedForOtherKind, SqlTextKind.Fragment, Partial = true)]
		public void EnableConstantExpressionInOrderByTest2([DataSources(TestProvName.AllYdb, ProviderName.SqlCe)] string context, [Values] bool enableConstantExpressionInOrderBy)
		{
			using var db  = GetDataContext(context, o => o.UseEnableConstantExpressionInOrderBy(enableConstantExpressionInOrderBy));

			var q =
			(
				from p in db.ComplexPerson
				where p.ID.In(1, 3)
				orderby 1 descending , p.Name.LastName descending
				select new
				{
					p.ID,
					p.Name.LastName
				}
			)
			.ToList();

			Assert.That(q[0].ID, Is.EqualTo(enableConstantExpressionInOrderBy ? 3 : 1));
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextAllowedForOtherKind, SqlTextKind.Fragment, Partial = true)]
		public void EnableConstantExpressionInOrderByTest3([DataSources(TestProvName.AllYdb, ProviderName.SqlCe)] string context, [Values] bool enableConstantExpressionInOrderBy)
		{
			using var db  = GetDataContext(context, o => o.UseEnableConstantExpressionInOrderBy(enableConstantExpressionInOrderBy));

			var q =
			(
				from p in db.ComplexPerson
				where p.ID.In(1, 3)
				orderby 1, p.Name.LastName
				select p
			)
			.ToList();

			Assert.That(q[0].ID, Is.EqualTo(enableConstantExpressionInOrderBy ? 1 : 3));
		}

		[Test]
		public void RemoveOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query = db.Parent1
					.OrderBy(p => p.ParentID)
					.Take(2)
					.OrderByDescending(p => p.ParentID)
					.RemoveOrderBy();

			var queryAst = query.GetSelectQuery();
			queryAst.OrderBy.Items.Count.ShouldBe(1);
			queryAst.OrderBy.Items[0].IsDescending.ShouldBe(false);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4586")]
		public void OrderByDescendingWithSkipTakeKeepsOrderInFinalSelect([DataSources(false)] string context)
		{
			using var db  = GetDataConnection(context);

			var result = db.Person.AsQueryable().Where(x => x.FirstName.StartsWith("J"))
				.OrderByDescending(x => x.ID)
				.Skip(1)
				.Take(2)
				.ToArray();

			Assert.That(result, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].ID, Is.EqualTo(3));
				Assert.That(result[1].ID, Is.EqualTo(1));
			}

			var selects = db.LastQuery!.Split(["SELECT"], StringSplitOptions.None).Length - 1;

			Assert.That(selects, Is.EqualTo(1).Or.EqualTo(2).Or.EqualTo(3));

			var expectedOrders = selects switch
			{
				1 => 1,
				_ => 2
			};

			Assert.That(expectedOrders, Is.EqualTo(db.LastQuery.Split(["ORDER BY"], StringSplitOptions.None).Length - 1));
		}

		#region OrderBy with NULLS FIRST/LAST

		sealed class NullsTable
		{
			[PrimaryKey]
			public int  Id    { get; set; }
			public int  Grp   { get; set; }
			public int? Value { get; set; }
		}

		static readonly NullsTable[] _nullsData =
		[
			new NullsTable { Id = 1, Grp = 1, Value = 3    },
			new NullsTable { Id = 2, Grp = 1, Value = null },
			new NullsTable { Id = 3, Grp = 1, Value = 1    },
			new NullsTable { Id = 4, Grp = 1, Value = null },
			new NullsTable { Id = 5, Grp = 1, Value = 2    },
		];

		// Take(3) makes the surviving set depend on the requested NULLS position, so the
		// order-insensitive AssertQuery comparison still validates NULLS placement.

		[Test]
		public void OrderByNulls(
			[DataSources] string context,
			[Values(Sql.NullsPosition.First, Sql.NullsPosition.Last)] Sql.NullsPosition nulls,
			[Values] bool descending)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_nullsData);

			var ordered = descending
				? t.OrderByDescending(x => x.Value, nulls)
				: t.OrderBy          (x => x.Value, nulls);

			AssertQuery(ordered
				.ThenBy(x => x.Id)
				.Take(3));
		}

		[Test]
		public void ThenByNulls(
			[DataSources] string context,
			[Values(Sql.NullsPosition.First, Sql.NullsPosition.Last)] Sql.NullsPosition nulls,
			[Values] bool descending)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_nullsData);

			var ordered = t.OrderBy(x => x.Grp);

			var thenOrdered = descending
				? ordered.ThenByDescending(x => x.Value, nulls)
				: ordered.ThenBy          (x => x.Value, nulls);

			AssertQuery(thenOrdered
				.ThenBy(x => x.Id)
				.Take(3));
		}

		[Test]
		public void OrderByNullsNonNullableColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_nullsData);

			// Id is non-nullable, so the requested NULLS position is a no-op (optimized away), but must still produce correct results.
			AssertQuery(t
				.OrderBy(x => x.Id, Sql.NullsPosition.Last)
				.Take(3));
		}

		[Test]
		public void DefaultNullsPositionOption([DataSources] string context)
		{
			// The default lives on DataOptions (not in the expression tree), so AssertQuery can't model it.
			// Verify (provider-agnostically, native or emulated) that a plain OrderBy under the option produces
			// the same result as the explicit Sql.NullsPosition.Last overload.
			using var db = GetDataContext(context, o => o.UseDefaultNullsPosition(Sql.NullsPosition.Last));
			using var t  = db.CreateLocalTable(_nullsData);

			var byDefault = t
				.OrderBy(x => x.Value)
				.ThenBy(x => x.Id)
				.Take(3)
				.Select(x => x.Id)
				.ToList();

			var byExplicit = t
				.OrderBy(x => x.Value, Sql.NullsPosition.Last)
				.ThenBy(x => x.Id)
				.Take(3)
				.Select(x => x.Id)
				.ToList();

			byDefault.ShouldBe(byExplicit);
		}

		[Test]
		public void ExplicitNullsNoneOptsOutOfDefault([DataSources] string context)
		{
			// An explicit Sql.NullsPosition.None must opt out of the configured default (not be treated as
			// "unspecified"). So the result of an explicit-None ordering must be invariant to the default value:
			// running under default First vs default Last must produce the same (provider-default) ordering.
			List<int> RunWithDefault(Sql.NullsPosition defaultNulls)
			{
				using var db = GetDataContext(context, o => o.UseDefaultNullsPosition(defaultNulls));
				using var t  = db.CreateLocalTable(_nullsData);

				return t
					.OrderBy(x => x.Value, Sql.NullsPosition.None)
					.ThenBy(x => x.Id)
					.Take(3)
					.Select(x => x.Id)
					.ToList();
			}

			RunWithDefault(Sql.NullsPosition.First).ShouldBe(RunWithDefault(Sql.NullsPosition.Last));
		}

		[Test]
		public void OrderByWithComparerIsNotTranslated([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_nullsData);

			// A custom IComparer<T> has no SQL equivalent, so the BCL comparer overloads must be declined
			// rather than silently translated as a plain OrderBy (which would ignore the comparer).
			Action act = () => t.OrderBy(x => x.Value, Comparer<int?>.Default).ToList();
			act.ShouldThrow<LinqToDBException>();
		}

		#endregion

		[Test]
		public void OrderByBooleanColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Types
				.OrderBy(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray();

			db.Types
				.OrderBy(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void OrderByBooleanColumnDescending([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Types
				.OrderByDescending(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray();

			db.Types
				.OrderByDescending(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void OrderByNullableBooleanColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Types2
				.OrderBy(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray();

			db.Types2
				.OrderBy(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void OrderByNullableBooleanColumnDescending([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Types2
				.OrderByDescending(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray();

			db.Types2
				.OrderByDescending(t => t.BoolValue)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray()
				.ShouldBe(expected);
		}

		// Access-only: the other providers place NULL by their own DefaultNullsOrdering.
		[Test]
		public void OrderByOuterJoinedBooleanKey([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var expectedQuery =
				from p in Parent
				join t in Types2 on p.ParentID + 8 equals t.ID into g
				from t in g.DefaultIfEmpty()
				orderby t?.BoolValue, p.ParentID
				select p.ParentID;

			var query =
				from p in db.Parent
				join t in db.Types2 on p.ParentID + 8 equals t.ID into g
				from t in g.DefaultIfEmpty()
				orderby t!.BoolValue, p.ParentID
				select p.ParentID;

			var expected = expectedQuery.ToArray();

			query
				.ToArray()
				.ShouldBe(expected);
		}

		sealed class BoolAsInt16Table
		{
			[PrimaryKey]                        public int  Id   { get; set; }
			[Column(DataType = DataType.Int16)] public bool Flag { get; set; }
		}

		static readonly BoolAsInt16Table[] _boolAsInt16Data =
		[
			new BoolAsInt16Table { Id = 1, Flag = true  },
			new BoolAsInt16Table { Id = 2, Flag = false },
			new BoolAsInt16Table { Id = 3, Flag = true  },
			new BoolAsInt16Table { Id = 4, Flag = false },
		];

		// Access-only: several providers cannot seed a bool mapped to Int16.
		[Test]
		public void OrderByBooleanStoredAsInt16([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_boolAsInt16Data);

			var expected = _boolAsInt16Data
				.OrderBy(r => r.Flag)
				.ThenBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray();

			t
				.OrderBy(r => r.Flag)
				.ThenBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void OrderByBooleanPredicate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Types
				.OrderBy(t => t.ID > 5)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray();

			db.Types
				.OrderBy(t => t.ID > 5)
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray()
				.ShouldBe(expected);
		}

		[Table("OrderBySubqueryTable")]
		sealed class OrderBySubqueryTable
		{
			[PrimaryKey]
			public int Id { get; set; }
			[Column]
			public string? LanguageId { get; set; }
			[Column]
			public string? Text { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2647")]
		public void OrderByCorrelatedCountSubquery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<OrderBySubqueryTable>();

			var query = db.GetTable<OrderBySubqueryTable>()
				.OrderBy(x => x.LanguageId)
				.ThenByDescending(ss => 
					db.GetTable<OrderBySubqueryTable>().Count(ss2 => ss2.Id == ss.Id) * 10000 / db.GetTable<OrderBySubqueryTable>().Count(ss3 => ss3.Id == ss.Id)
				);

			query.ToList();

			var selectQuery = query.GetSelectQuery();
			Assert.That(selectQuery.OrderBy.Items, Has.Count.EqualTo(2));
			Assert.That(selectQuery.OrderBy.Items[0].Expression.ElementType, Is.EqualTo(QueryElementType.Column));
		}

		[Table]
		public class OrderBySubqTranslation
		{
			[Column] public int LanguageId { get; set; }
			[Column] public int TextId { get; set; }
			[Column] public string? Text { get; set; }
			[Column] public string? TooltipText { get; set; }
		}

		[Table]
		public class OrderBySubqLanguage
		{
			[Column] public int LanguageID { get; set; }
			[Column] public string? Name { get; set; }
			[Column] public int AlternativeLanguageID { get; set; }
		}

		[Table]
		public class OrderBySubqText
		{
			[Column] public int Id { get; set; }
			[Column] public int Nr { get; set; }
			[Column] public bool ServerOnlyText { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5100")]
		public void OrderByCorrelatedSubqueryRequiresSingle([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer2008Plus, TestProvName.AllOracle)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<OrderBySubqTranslation>())
			using (db.CreateLocalTable<OrderBySubqLanguage>())
			using (db.CreateLocalTable<OrderBySubqText>())
			{
				db.Insert(new OrderBySubqTranslation() { LanguageId = 1, TextId = 1, Text = "bbb", TooltipText = "ccc" });
				db.Insert(new OrderBySubqLanguage() { LanguageID = 1, Name = "aaaa", AlternativeLanguageID = 1 });
				db.Insert(new OrderBySubqText() { Id = 1, Nr = 77 });

				Assert.That(()=>
					db.GetTable<OrderBySubqTranslation>()
						.OrderBy(tt =>
							db.GetTable<OrderBySubqLanguage>()
								.Where(l => l.AlternativeLanguageID == tt.LanguageId)
								.Select(l => l.LanguageID)
								.Count())
						.ThenBy(tt =>
							db.GetTable<OrderBySubqText>()
								.Where(t => t.Id == tt.TextId)
								.Select(t =>
									t.ServerOnlyText)).FirstOrDefault(),
					Throws.TypeOf<LinqToDBException>());

				var qrySorted = db.GetTable<OrderBySubqTranslation>()
						.OrderBy(tt =>
							db.GetTable<OrderBySubqLanguage>()
								.Where(l => l.AlternativeLanguageID == tt.LanguageId)
								.Select(l => l.LanguageID)
								.Count())
						.ThenBy(tt =>
							db.GetTable<OrderBySubqText>()
								.Where(t => t.Id == tt.TextId)
								.Select(t =>
									t.ServerOnlyText).Single());
				var translation1 = qrySorted.FirstOrDefault();
				var qryString = ((DataConnection) db).LastQuery;
			}
		}

		[Table]
		public class CleanUpTextTranslation
		{
			[Column] public int LanguageId { get; set; }
			[Column] public int TextId { get; set; }
			[Column] public string? Text { get; set; }
			[Column] public string? TooltipText { get; set; }
		}

		[Table]
		public class CleanUpText
		{
			[Column] public int Id { get; set; }
			[Column] public int Nr { get; set; }
			[Column] public bool ServerOnlyText { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5108")]
		public void RemoveOrderByClearsJoinedOrdering([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var textTranslationsData = new[]
			{
				new CleanUpTextTranslation() { LanguageId = 1, TextId = 1, Text = "bbb", TooltipText = "ccc" },
			};

			var textData = new[]
			{
				new CleanUpText() { Id = 1, Nr = 77, ServerOnlyText = true },
			};

			using var db = GetDataContext(context);

			using var translations = db.CreateLocalTable(textTranslationsData);
			using var texts = db.CreateLocalTable(textData);
			
			var qryUnsorted =
				from tt in db.GetTable<CleanUpTextTranslation>()
				select tt;

			var qrySortedJoin1 = from tt in qryUnsorted
				join t in db.GetTable<CleanUpText>() on tt.TextId equals t.Id
				orderby t.ServerOnlyText
				select tt;

			var qry = qrySortedJoin1.OrderBy(x => x.LanguageId);

			var sqlWithOrder = qry.ToSqlQuery().Sql;
			BaselinesManager.LogQuery(sqlWithOrder);

			var sqlWithOrderAst = qry.GetSelectQuery();

			sqlWithOrderAst.OrderBy.Items.Count.ShouldBe(2);
			sqlWithOrderAst.OrderBy.Items[0].Expression.ShouldBeOfType<SqlField>().Name.ShouldBe("LanguageId");
			sqlWithOrderAst.OrderBy.Items[1].Expression.ShouldBeOfType<SqlField>().Name.ShouldBe("ServerOnlyText");

			var noOrderBy = qry.RemoveOrderBy();

			var sqlNoOrder = noOrderBy.ToSqlQuery().Sql;
			BaselinesManager.LogQuery(sqlNoOrder);

			var sqlNoOrderAst = noOrderBy.GetSelectQuery();
			sqlNoOrderAst.OrderBy.Items.Count.ShouldBe(0);
		}

		[Table]
		public class ConcatOrderTextTranslation
		{
			[Column] public int LanguageId { get; set; }
			[Column] public int TextId { get; set; }
			[Column] public string? Text { get; set; }
			[Column] public string? TooltipText { get; set; }
		}

		[Table]
		public class ConcatOrderLanguage
		{
			[Column] public int LanguageID { get; set; }
			[Column] public string? Name { get; set; }
			[Column] public int AlternativeLanguageID { get; set; }
		}

		[Table]
		public class ConcatOrderText
		{
			[Column] public int Id { get; set; }
			[Column] public int Nr { get; set; }
			[Column] public bool ServerOnlyText { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5111")]
		public void ConcatenateOrderByKeepsSubqueryOrdering([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var textTranslationsData = new[]
			{
				new ConcatOrderTextTranslation { LanguageId = 1, TextId = 1, Text = "1aaa", TooltipText = "4bbb" },
				new ConcatOrderTextTranslation { LanguageId = 1, TextId = 2, Text = "2aaa", TooltipText = "3bbb" },
				new ConcatOrderTextTranslation { LanguageId = 2, TextId = 3, Text = "3aaa", TooltipText = "2bbb" },
				new ConcatOrderTextTranslation { LanguageId = 2, TextId = 4, Text = "4aaa", TooltipText = "1bbb" }
			};

			var languagesData = new[]
			{
				new ConcatOrderLanguage { LanguageID = 1, Name = "aaaa", AlternativeLanguageID = 2 },
				new ConcatOrderLanguage { LanguageID = 2, Name = "bbbb", AlternativeLanguageID = 1 }
			};

			var textsData = new[]
			{
				new ConcatOrderText { Id = 1, Nr = 77, ServerOnlyText = true },
				new ConcatOrderText { Id = 2, Nr = 78, ServerOnlyText = true },
				new ConcatOrderText { Id = 3, Nr = 79, ServerOnlyText = true },
				new ConcatOrderText { Id = 4, Nr = 80, ServerOnlyText = true }
			};

			using var db = GetDataContext(context);

			using var textTranslations = db.CreateLocalTable<ConcatOrderTextTranslation>(textTranslationsData);
			using var languages = db.CreateLocalTable<ConcatOrderLanguage>(languagesData);
			using var texts = db.CreateLocalTable<ConcatOrderText>(textsData);

			using var disp = db.UseLinqOptions(o => o.WithConcatenateOrderBy(true));

			var qrySorted1 =
				textTranslations
					.OrderBy(tt =>
						languages
							.Where(l => l.AlternativeLanguageID == tt.LanguageId)
							.Select(l => l.LanguageID)
							.Count())
					.ThenBy(tt =>
						texts
							.Where(t => t.Id == tt.TextId)
							.Select(t =>
								t.ServerOnlyText).Single());

			var qrySorted2A =
				qrySorted1
					.ThenBy(tt => tt.TooltipText);

			var sqA = qrySorted2A.GetSelectQuery();

			sqA.OrderBy.Items.Count.ShouldBe(3);
			sqA.OrderBy.Items[2].Expression.ShouldBeOfType<SqlField>().Name.ShouldBe("TooltipText");

			var qrySorted2B =
				qrySorted1
					.OrderBy(tt => tt.TooltipText);

			var sqB = qrySorted2B.GetSelectQuery();

			sqB.OrderBy.Items.Count.ShouldBe(3);
			sqB.OrderBy.Items[2].Expression.ShouldBeOfType<SqlField>().Name.ShouldBe("TooltipText");
		}
	}
}
