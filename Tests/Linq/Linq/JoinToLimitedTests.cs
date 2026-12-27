using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class JoinToLimitedTests : TestBase
	{
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void LeftJoinToTop([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).DefaultIfEmpty().Take(1)
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).DefaultIfEmpty().Take(1)
					  select new { o, c };

			AreEqual(exp, act);
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void LeftJoinToTopWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  from c in Child.Where(x => x.ParentID == o.ParentID).OrderByDescending(x => x.ChildID).DefaultIfEmpty().Take(1)
					  select new { o, c };

			var act = from o in db.Parent
					  from c in db.Child.Where(x => x.ParentID == o.ParentID).OrderByDescending(x => x.ChildID).DefaultIfEmpty().Take(1)
					  select new { o, c };

			AreEqual(exp, act);
		}

		// Sybase escalates TOP 1 closure in subquery to all query
		[Test]
		public void LeftJoinLimited([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child.Take(1) on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).DefaultIfEmpty()
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child.Take(1) on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).DefaultIfEmpty()
					  select new { o, c };

			AreEqual(exp, act);
		}

		// Sybase escalates TOP 1 closure in subquery to all query
		[Test]
		public void LeftJoinLimitedWhere([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  from c in Child.OrderByDescending(x => x.ChildID).Take(1).Where(x => x.ParentID == o.ParentID).DefaultIfEmpty()
					  select new { o, c };

			var act = from o in db.Parent
					  from c in db.Child.OrderByDescending(x => x.ChildID).Take(1).Where(x => x.ParentID == o.ParentID).DefaultIfEmpty()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void LeftJoinLimited2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).Take(1).DefaultIfEmpty()
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).Take(1).DefaultIfEmpty()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void LeftJoinToDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.DefaultIfEmpty().Distinct()
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.DefaultIfEmpty().Distinct()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void LeftJoinToDistinctWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  from c in Child.Where(x => x.ParentID == o.ParentID).DefaultIfEmpty().Distinct()
					  select new { o, c };

			var act = from o in db.Parent
					  from c in db.Child.Where(x => x.ParentID == o.ParentID).DefaultIfEmpty().Distinct()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void LeftJoinDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child.Distinct() on o.ParentID equals c.ParentID into cg
					  from c in cg.DefaultIfEmpty()
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child.Distinct() on o.ParentID equals c.ParentID into cg
					  from c in cg.DefaultIfEmpty()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void LeftJoinDistinctWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  from c in Child.Distinct().Where(x => x.ParentID == o.ParentID).DefaultIfEmpty()
					  select new { o, c };

			var act = from o in db.Parent
					  from c in db.Child.Distinct().Where(x => x.ParentID == o.ParentID).DefaultIfEmpty()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void LeftJoinDistinct2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.Distinct().DefaultIfEmpty()
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.Distinct().DefaultIfEmpty()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void InnerJoinToTop([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).Take(1)
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).Take(1)
					  select new { o, c };

			AreEqual(exp, act);
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void InnerJoinToTopWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  from c in Child.Where(x => x.ParentID == o.ParentID).OrderByDescending(x => x.ChildID).Take(1)
					  select new { o, c };

			var act = from o in db.Parent
					  from c in db.Child.Where(x => x.ParentID == o.ParentID).OrderByDescending(x => x.ChildID).Take(1)
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void InnerJoinLimited([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child.Take(1) on o.ParentID equals c.ParentID into cg
					  from c in cg
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child.Take(1) on o.ParentID equals c.ParentID into cg
					  from c in cg
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void InnerJoinLimitedWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  from c in Child.Take(1).Where(x => x.ParentID == o.ParentID)
					  select new { o, c };

			var act = from o in db.Parent
					  from c in db.Child.Take(1).Where(x => x.ParentID == o.ParentID)
					  select new { o, c };

			AreEqual(exp, act);
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void InnerJoinLimited2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).Take(1)
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.OrderByDescending(x => x.ChildID).Take(1)
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void InnerJoinToDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.Distinct()
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.Distinct()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void InnerJoinToDistinctWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  from c in Child.Where(x => x.ParentID == o.ParentID).Distinct()
					  select new { o, c };

			var act = from o in db.Parent
					  from c in db.Child.Where(x => x.ParentID == o.ParentID).Distinct()
					  select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void InnerJoinDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp =
					from o in Parent
					join c in Child.Distinct() on o.ParentID equals c.ParentID into cg
					from c in cg
					select new { o, c };

			var act =
					from o in db.Parent
					join c in db.Child.Distinct() on o.ParentID equals c.ParentID into cg
					from c in cg
					select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void InnerJoinDistinctWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp =
					from o in Parent
					from c in Child.Distinct().Where(x => x.ParentID == o.ParentID)
					select new { o, c };

			var act =
					from o in db.Parent
					from c in db.Child.Distinct().Where(x => x.ParentID == o.ParentID)
					select new { o, c };

			AreEqual(exp, act);
		}

		[Test]
		public void InnerJoinDistinct2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var exp = from o in Parent
					  join c in Child on o.ParentID equals c.ParentID into cg
					  from c in cg.Distinct()
					  select new { o, c };

			var act = from o in db.Parent
					  join c in db.Child on o.ParentID equals c.ParentID into cg
					  from c in cg.Distinct()
					  select new { o, c };

			AreEqual(exp, act);
		}

		// Both tests below put a limited query on the FROM side of a multi-source FROM and read more rows
		// than its own limit, so a provider that escalates the TOP to the whole joined result returns one
		// row instead of two. The count assertion on the expected side is what keeps them sensitive: with
		// a single child the two outcomes coincide and the tests would pass against the defect.
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5865")]
		public void JoinFromLimited([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expParents = Parent
				.Where(p => p.ParentID == 2)
				.Take(1);

			var actParents = db.Parent
				.Where(p => p.ParentID == 2)
				.Take(1);

			var exp = from p in expParents
					  from c in Child.Where(c => c.ParentID == p.ParentID)
					  select new { p.ParentID, c.ChildID };

			var act = from p in actParents
					  from c in db.Child.Where(c => c.ParentID == p.ParentID)
					  select new { p.ParentID, c.ChildID };

			exp.Count()
				.ShouldBe(2);
			AreEqual(exp, act);
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5865")]
		public void CrossJoinFromLimited([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expParents = Parent
				.Where(p => p.ParentID == 2)
				.Take(1);

			var actParents = db.Parent
				.Where(p => p.ParentID == 2)
				.Take(1);

			var exp = from p in expParents
					  from c in Child.Where(c => c.ParentID == 2)
					  select new { p.ParentID, c.ChildID };

			var act = from p in actParents
					  from c in db.Child.Where(c => c.ParentID == 2)
					  select new { p.ParentID, c.ChildID };

			exp.Count()
				.ShouldBe(2);
			AreEqual(exp, act);
		}

		// The loss the rule accepts. A limited source LEFT JOINed to the "one" side on its whole primary key
		// returns exactly one row per limited row, so escalating the TOP to the joined result picks the same
		// rows - ASE answers this correctly, and it is refused here anyway. The rule reads neither join
		// cardinality nor key uniqueness, and narrowing it would take unique-key analysis plus a purity check
		// on the enclosing query, for one provider: the simpler rule is kept and the loss is pinned instead.
		// The limits of any future exception are the four shapes that are wrong on ASE today: a WHERE on the
		// joined column, an outer ORDER BY, an INNER JOIN dropping an unmatched row, and a LEFT JOIN to the
		// "many" side (LeftJoinLimited above).
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5865")]
		public void LeftJoinFromLimitedToUniqueKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expChildren = Child
				.Where(c => c.ParentID == 2)
				.Take(2);

			var actChildren = db.Child
				.Where(c => c.ParentID == 2)
				.Take(2);

			var exp = from c in expChildren
					  join p in Parent on c.ParentID equals p.ParentID into pg
					  from p in pg.DefaultIfEmpty()
					  select new { c.ChildID, ParentID = p == null ? (int?)null : p.ParentID };

			var act = from c in actChildren
					  join p in db.Parent on c.ParentID equals p.ParentID into pg
					  from p in pg.DefaultIfEmpty()
					  select new { c.ChildID, ParentID = p == null ? (int?)null : p.ParentID };

			// One row per limited child, so the limit and the joined result agree: every other provider
			// returns both rows, and so would ASE if the shape reached it.
			exp.Count()
				.ShouldBe(2);
			AreEqual(exp, act);
		}
	}
}
