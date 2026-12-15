using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.DataProvider
{
	[TestFixture]
	public class DuckDBTests : TestBase
	{
		const string NonInnerCorrelatedJoinError = "Not implemented Error: Non-inner join on correlated columns not supported";

		// DuckDB's own rewrite: an UPDATE setter whose correlated LEFT JOIN DuckDB refused.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinInUpdateSetter([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable("ParentCopy", Parent.Select(p => new Parent { ParentID = p.ParentID, Value1 = p.Value1 }));
			using var children = db.CreateLocalTable("ChildCopy",  Child.Select(c => new Child { ParentID = c.ParentID, ChildID = c.ChildID }));

			parents
				.Set(
					p => p.Value1,
					p => children
						.Where(c => c.ParentID == p.ParentID)
						.DefaultIfEmpty(new Child { ParentID = -100 })
						.Select(c => c.ParentID)
						.Sum())
				.Update();

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Value1 = (int?)Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ParentID)
						.DefaultIfEmpty(-100)
						.Sum(),
				})
				.OrderBy(p => p.ParentID)
				.ToList();

			parents
				.OrderBy(p => p.ParentID)
				.Select(p => new { p.ParentID, p.Value1 })
				.ToList()
				.ShouldBe(expected);
		}

		// DuckDB's own rewrite: EXISTS and IN over a correlated LEFT JOIN, both refused by DuckDB.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinInExpressionSubquery([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var exists = db.Parent
				.LoadWith(p => p.Children)
				.Where(p => p.Children
					.DefaultIfEmpty()
					.Select(c => c == null ? -1 : c.ChildID)
					.Any(x => x < 0))
				.Select(p => p.ParentID);

			AssertQuery(exists);

			var contains = db.Parent
				.LoadWith(p => p.Children)
				.Where(p => p.Children
					.DefaultIfEmpty(new Child { ChildID = -1 })
					.Select(c => c.ChildID)
					.Contains(-1))
				.Select(p => p.ParentID);

			AssertQuery(contains);
		}

		// DuckDB's own rewrite: only the outer-reading conjunct moves, the one reading no outer column stays in ON.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinKeepsLocalCondition([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from g in db.GrandChild
							.Where(g => g.ChildID == c.ChildID && g.ParentID == p.Value1)
							.DefaultIfEmpty()
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: a conjunct reading only the outer query, which DuckDB refused in ON.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinOuterOnlyCondition([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from g in db.GrandChild.LeftJoin(g => g.ChildID == c.ChildID && p.Value1 != null)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: a conjunct reading the left side and the outer query moves, DuckDB binds it as an implicit LATERAL.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinReadingLeftAndOuterCondition([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from g in db.GrandChild.LeftJoin(g => g.ChildID == c.ChildID && c.ParentID == p.Value1)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite, with a derived query as the left side the moved conjunct reads.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinReadingDerivedLeftSide([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var children = db.Child
				.Where(c => c.ChildID > 0)
				.Distinct();

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from c in children
						from g in db.GrandChild.LeftJoin(g => g.ChildID == c.ChildID && c.ParentID == p.ParentID)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		[Table]
		sealed class NullableKeyOuter
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int? K  { get; set; }
		}

		[Table]
		sealed class NullableKeyInner
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int? K  { get; set; }
			[Column]     public int  V  { get; set; }
		}

		// DuckDB's own rewrite: a moved comparison of nullable keys still matches NULL to NULL.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinMovedComparisonKeepsNullMatch([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(new[]
			{
				new NullableKeyOuter { Id = 1, K = null },
				new NullableKeyOuter { Id = 2, K = 1    },
				new NullableKeyOuter { Id = 3, K = 3    },
			});
			using var inner = db.CreateLocalTable(new[]
			{
				new NullableKeyInner { Id = 10, K = null, V = 5 },
				new NullableKeyInner { Id = 11, K = 1,    V = 7 },
				new NullableKeyInner { Id = 12, K = 2,    V = 9 },
			});

			var query =
				from o in outer
				select new
				{
					o.Id,
					Sum = (
						from r in db.SelectQuery(() => 1)
						from i in inner
							.Where(i => i.K == o.K)
							.DefaultIfEmpty()
						select (int?)i.V
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: a correlated LEFT JOIN inside a LATERAL body, which DuckDB refused.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinInLateralBody([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from u in db.Person
				from x in (
					from c in db.Child.Where(c => c.ParentID == 1)
					from l in db.Patient.LeftJoin(l => l.PersonID == u.ID)
					select new
					{
						c.ChildID,
						PersonID = (int?)l.PersonID,
					}
				)
				.AsSubQuery()
				select new
				{
					u.ID,
					x.ChildID,
					x.PersonID,
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite, with a derived query as the joined source.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinOverDerivedSource([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var counts = db.GrandChild
				.GroupBy(g => g.ParentID)
				.Select(gr => new { gr.Key, Cnt = gr.Count() });

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from x in counts.LeftJoin(x => x.Key == p.ParentID)
						select (int?)x.Cnt ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite, with a CTE as the joined source.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinOverCteSource([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.GrandChild
				.Where(g => g.GrandChildID > 0)
				.AsCte(b => b.HasName("GrandChildCte"));

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from g in cte.LeftJoin(g => g.ChildID == c.ChildID && g.ParentID == p.Value1)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: the wrapper reads no column and renders SELECT * over its source.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinWithNoReadColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Count = p.Children
						.DefaultIfEmpty()
						.Count(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: the moved conjunct reads two outer query levels.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinReadingTwoOuterLevels([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						select (
							from r in db.SelectQuery(() => 1)
							from g in db.GrandChild.LeftJoin(g => g.ParentID == p.ParentID && g.ChildID == c.ChildID)
							select g.GrandChildID ?? -1
						)
						.Sum()
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite, inside each leg of a Concat.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinInSetOperationLeg([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from r in db.SelectQuery(() => 1)
						from c in db.Child.LeftJoin(c => c.ParentID == p.ParentID)
						select (int?)c.ChildID ?? -1
					)
					.Concat(
						from r in db.SelectQuery(() => 2)
						from g in db.GrandChild.LeftJoin(g => g.ParentID == p.ParentID)
						select g.GrandChildID ?? -1)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: a DELETE filtered through a correlated LEFT JOIN, which DuckDB refused.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinInDelete([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable("ParentCopy", Parent.Select(p => new Parent { ParentID = p.ParentID, Value1 = p.Value1 }));
			using var children = db.CreateLocalTable("ChildCopy",  Child.Select(c => new Child { ParentID = c.ParentID, ChildID = c.ChildID }));

			parents
				.Where(p => children
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => c == null ? -1 : c.ChildID)
					.Any(x => x < 0))
				.Delete();

			var expected = Parent
				.Where(p => Child.Any(c => c.ParentID == p.ParentID))
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			parents
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList()
				.ShouldBe(expected);
		}

		// DuckDB's own rewrite: an INSERT ... SELECT value read through a correlated LEFT JOIN, which DuckDB refused.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinInInsertSelect([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db       = GetDataContext(context);
			using var target   = db.CreateLocalTable<Parent>("ParentTarget");
			using var children = db.CreateLocalTable("ChildCopy", Child.Select(c => new Child { ParentID = c.ParentID, ChildID = c.ChildID }));

			db.Parent.Insert(
				target,
				p => new Parent
				{
					ParentID = p.ParentID,
					Value1   = children
						.Where(c => c.ParentID == p.ParentID)
						.DefaultIfEmpty(new Child { ParentID = -100 })
						.Select(c => c.ParentID)
						.Sum(),
				});

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Value1 = (int?)Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ParentID)
						.DefaultIfEmpty(-100)
						.Sum(),
				})
				.OrderBy(p => p.ParentID)
				.ToList();

			target
				.OrderBy(p => p.ParentID)
				.Select(p => new { p.ParentID, p.Value1 })
				.ToList()
				.ShouldBe(expected);
		}

		// DuckDB's own rewrite: the joined side's nested INNER join stays on the wrapper.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinWithNestedInnerJoin([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from x in (
							from g in db.GrandChild
							join pp in db.Parent on g.ParentID equals pp.ParentID
							where g.ParentID == p.Value1 && g.ChildID == c.ChildID
							select g
						)
						.DefaultIfEmpty()
						select x.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: a moved unit reads the left side while the joined side carries a nested INNER join.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinReadingLeftWithNestedInnerJoin([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from x in (
							from g in db.GrandChild
							join pp in db.Parent on g.ParentID equals pp.ParentID
							where g.ChildID == c.ChildID && c.ParentID == p.Value1
							select g
						)
						.DefaultIfEmpty()
						select x.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: the second LEFT JOIN's moved OR reads the first join's source, which the same pass wrapped.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinReadingEarlierWrappedSource([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from r in db.SelectQuery(() => 1)
						from c in db.Child.LeftJoin(c => c.ParentID == p.ParentID)
						from g in db.GrandChild.LeftJoin(g => g.ChildID == (int?)c.ChildID || g.ParentID == p.Value1)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB's own rewrite: an OR condition reading the outer query moves whole.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinOrConditionMovesWhole([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from r in db.SelectQuery(() => 1)
						from g in db.GrandChild.LeftJoin(g => g.ParentID == p.ParentID - 1 || g.ParentID == p.ParentID + 1)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		// DuckDB keeps refusing a RIGHT JOIN that reads the outer query: the rewrite handles LEFT joins only.
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = NonInnerCorrelatedJoinError)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedRightJoinStaysRefused([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from c in db.Child
						from g in db.GrandChild.RightJoin(g => c.ChildID == g.ChildID && g.ParentID == p.ParentID)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			query.ToList();
		}

		// DuckDB keeps refusing a joined side with a nested RIGHT join: the rewrite admits nested INNER joins only.
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = NonInnerCorrelatedJoinError)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinOverNestedRightJoinStaysRefused([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from x in (
							from g in db.GrandChild
							from pp in db.Parent.RightJoin(pp => pp.ParentID == g.ParentID)
							where g.ParentID == p.ParentID && g.ChildID == c.ChildID
							select g
						)
						.DefaultIfEmpty()
						select x.GrandChildID ?? -1
					)
					.Sum(),
				};

			query.ToList();
		}

		// DuckDB keeps refusing a unit that reads a nested join's table and the outer query.
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = NonInnerCorrelatedJoinError)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinReadingNestedJoinTableStaysRefused([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from x in (
							from g in db.GrandChild
							join pp in db.Parent on g.ParentID equals pp.ParentID
							where g.ParentID == p.ParentID && g.ChildID == c.ChildID && pp.Value1 == p.Value1
							select g
						)
						.DefaultIfEmpty()
						select x.GrandChildID ?? -1
					)
					.Sum(),
				};

			query.ToList();
		}

		// DuckDB's own rewrite: an OR reading the left side and the outer query moves whole into an implicit LATERAL.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6637")]
		public void CorrelatedLeftJoinOrReadingLeftAndOuter([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					p.ParentID,
					Sum = (
						from c in p.Children
						from g in db.GrandChild.LeftJoin(g => g.ParentID == p.ParentID || g.ChildID == c.ChildID)
						select g.GrandChildID ?? -1
					)
					.Sum(),
				};

			AssertQuery(query);
		}

		[Table]
		sealed class BetweenUsesRow
		{
			[PrimaryKey]                       public int      Id    { get; set; }
			[Column(DataType = DataType.Date)] public DateTime Day   { get; set; }
			[Column]                           public DateTime Stamp { get; set; }

			public static readonly BetweenUsesRow[] Data =
			[
				new() { Id = 1, Day = new DateTime(2020, 1, 1), Stamp = new DateTime(2020, 1, 1, 0, 15, 0) },
				new() { Id = 2, Day = new DateTime(2020, 1, 2), Stamp = new DateTime(2020, 1, 2, 12, 0, 0) },
			];
		}

		// DuckDB types a parameter by what it is compared with and binds one its uses type differently as text. A timestamp value
		// of a BETWEEN beside a date bound is cast to its type in every use of the statement, so each use keeps the value's time.
		[Test]
		public void BetweenValueKeepsItsTypeInEveryUse([IncludeDataSources(true, ProviderName.DuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(BetweenUsesRow.Data);

			var value = new DateTime(2020, 1, 2, 12, 0, 0);
			var high  = new DateTime(2020, 1, 2, 6, 0, 0);

			// Beside a date the query computes: with its time the value is above the second row's date too.
			table
				.Where(r => Sql.Between(value, r.Day, high) || value <= r.Stamp.Date)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBeEmpty();

			// A use in a correlated subquery.
			table
				.Where(r => Sql.Between(value, r.Day, high) || table.Any(x => x.Id == r.Id && value >= x.Stamp.Date))
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([1, 2]);

			// A use in date arithmetic over a column.
			table
				.Where(r => Sql.Between(value, r.Day, high) || value.AddDays(r.Id - 2) <= r.Stamp)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2]);

			DateTime? none = null;

			table
				.Where(r => Sql.Between(none, r.Day, high) || r.Stamp == none)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBeEmpty();
		}
	}
}
