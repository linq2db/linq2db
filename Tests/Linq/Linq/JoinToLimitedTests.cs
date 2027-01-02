using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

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

		[Table("LimitedMaster")]
		sealed class LimitedMaster
		{
			[Column, PrimaryKey]  public int     Id   { get; set; }
			[Column(Length = 10)] public string? Name { get; set; }

			public static readonly LimitedMaster[] Data =
			[
				new() { Id = 1, Name = "A" },
				new() { Id = 2, Name = "B" },
				new() { Id = 3, Name = "C" },
			];
		}

		[Table("LimitedDetail")]
		sealed class LimitedDetail
		{
			[Column, PrimaryKey] public int Id       { get; set; }
			[Column]             public int MasterId { get; set; }

			static readonly int[] _masterIds = [1, 2, 1, 2, 3, 3, 3, 1, 2];

			public static LimitedDetail[] Rows(int count)
			{
				return _masterIds
					.Take(count)
					.Select((masterId, i) => new LimitedDetail { Id = i + 1, MasterId = masterId })
					.ToArray();
			}
		}

		// Sybase ASE is the provider of the report; SQLite is the control.
		[ActiveIssue(6871, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was",
			Details = "The query returns 2 rows instead of 1. Measured on Sybase.Managed; the native client and the assertion on the Id were not run. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6871")]
		public void JoinToDistinctOverLimitedSource([IncludeDataSources(true, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context)
		{
			using var db      = GetDataContext(context);
			using var masters = db.CreateLocalTable(LimitedMaster.Data);

			var names = masters
				.Where(m => m.Id >= 2)
				.Take(1)
				.Select(m => m.Name)
				.Distinct();

			var query =
				from n in names
				join m in masters on n equals m.Name
				select new { m.Id, m.Name };

			var result = query.ToList();

			result.Count.ShouldBe(1);
			result[0].Id.ShouldBeOneOf(2, 3);
		}

		// Sybase ASE is the provider of the report; SQLite is the control.
		[ActiveIssue(6871, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2, 3, 4, 5, 6, 7]{1}but was",
			Details = "The cross join returns 14 rows instead of 7. Measured on Sybase.Managed; the native client and the assertion on the names were not run. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6871")]
		public void CrossJoinToDistinctOverLimitedSource([IncludeDataSources(true, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context)
		{
			using var db      = GetDataContext(context);
			using var masters = db.CreateLocalTable(LimitedMaster.Data);
			using var details = db.CreateLocalTable(LimitedDetail.Rows(7));

			var names = masters
				.Where(m => m.Id >= 2)
				.Take(1)
				.Select(m => m.Name)
				.Distinct();

			var query =
				from n in names
				from d in details
				select new { Name = n, d.Id };

			var result = query.ToList();

			result
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ShouldBe(new[] { 1, 2, 3, 4, 5, 6, 7 });

			result
				.Select(r => r.Name)
				.Distinct()
				.Count()
				.ShouldBe(1);
		}

		// Sybase ASE is the provider of the report; SQLite is the control.
		[ActiveIssue(6871, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "details counted by the groups",
			Details = "The groups count all 7 details instead of the 2 taken. Measured on Sybase.Managed; the native client and the assertion on the Ids were not run. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6871")]
		public void JoinToGroupByOverLimitedSource([IncludeDataSources(true, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context)
		{
			var data = LimitedDetail.Rows(7);

			using var db      = GetDataContext(context);
			using var details = db.CreateLocalTable(data);

			var groups = details
				.Take(2)
				.GroupBy(d => d.MasterId)
				.Select(g => new { g.Key, C = g.Count() });

			var query =
				from g in groups
				join d in details on g.Key equals d.MasterId
				select new { g.Key, g.C, d.Id };

			var result = query.ToList();

			// Take has no order, so any two details may be taken: check what holds for every choice.
			var taken = result
				.Select(r => new { r.Key, r.C })
				.Distinct()
				.ToList();

			taken
				.Sum(g => g.C)
				.ShouldBe(2, "details counted by the groups");

			var expectedIds = data
				.Where(d => taken.Any(g => g.Key == d.MasterId))
				.Select(d => d.Id);

			result
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ShouldBe(expectedIds);
		}

		// Sybase ASE is the provider of the report; SQLite is the control.
		[ActiveIssue(6871, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}3{1}but was",
			Details = "Take(3).Count() counts all 9 rows. Measured on Sybase.Managed; the native client was not run. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6871")]
		public void CountOverLimitedSource([IncludeDataSources(true, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context)
		{
			using var db      = GetDataContext(context);
			using var details = db.CreateLocalTable(LimitedDetail.Rows(9));

			var count = details
				.Take(3)
				.Count();

			count.ShouldBe(3);
		}
	}
}
