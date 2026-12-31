using System;
using System.Collections.Generic;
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
		const string WindowInLateralJoinError    = "Binder Error: LATERAL join cannot contain window functions!";

		// The DuckDB rewrite: an UPDATE setter whose correlated LEFT JOIN DuckDB refused.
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

		// The DuckDB rewrite: EXISTS and IN over a correlated LEFT JOIN, both refused by DuckDB.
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

		// The DuckDB rewrite: only the outer-reading conjunct moves, the one reading no outer column stays in ON.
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

		// The DuckDB rewrite: a conjunct reading only the outer query, which DuckDB refused in ON.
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

		// The DuckDB rewrite: a conjunct reading the left side and the outer query moves, DuckDB binds it as an implicit LATERAL.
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

		// The DuckDB rewrite, with a derived query as the left side the moved conjunct reads.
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

		// The DuckDB rewrite: a moved comparison of nullable keys still matches NULL to NULL.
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

		// The DuckDB rewrite: a correlated LEFT JOIN inside a LATERAL body, which DuckDB refused.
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

		// The DuckDB rewrite, with a derived query as the joined source.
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

		// The DuckDB rewrite, with a CTE as the joined source.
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

		// The DuckDB rewrite: the wrapper reads no column and renders SELECT * over its source.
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

		// The DuckDB rewrite: the moved conjunct reads two outer query levels.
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

		// The DuckDB rewrite, inside each leg of a Concat.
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

		// The DuckDB rewrite: a DELETE filtered through a correlated LEFT JOIN, which DuckDB refused.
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

		// The DuckDB rewrite: an INSERT ... SELECT value read through a correlated LEFT JOIN, which DuckDB refused.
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

		// The DuckDB rewrite: the joined side's nested INNER join stays on the wrapper.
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

		// The DuckDB rewrite: a moved unit reads the left side while the joined side carries a nested INNER join.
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

		// The DuckDB rewrite: the second LEFT JOIN's moved OR reads the first join's source, which the same pass wrapped.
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

		// The DuckDB rewrite: an OR condition reading the outer query moves whole.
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

		// The DuckDB rewrite: an OR reading the left side and the outer query moves whole into an implicit LATERAL.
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

		// The DuckDB rewrite: a window reads the parent group's count in PARTITION BY, a LAG default, FILTER, a ROWS frame offset
		// and the sort key of a RANGE frame.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsOuterColumnInEveryClause([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Partitioned = (
						from d in db.Child
						where d.ParentID == g.Key
						orderby d.ChildID
						select Sql.Window.Count(f => f.PartitionBy(d.ChildID % 10 < g.Count() ? 1 : 0))
					)
					.First(),
					LagDefault = (
						from d in db.Child
						where d.ParentID == g.Key
						orderby d.ChildID
						select Sql.Window.Lag(d.ChildID, 1, g.Count(), f => f.OrderBy(d.ChildID))
					)
					.First(),
					Filtered = (
						from d in db.Child
						where d.ParentID == g.Key
						orderby d.ChildID
						select Sql.Window.Count(f => f.Filter(d.ChildID % 10 < g.Count()))
					)
					.First(),
					RowsFrame = (
						from d in db.Child
						where d.ParentID == g.Key
						orderby d.ChildID descending
						select Sql.Window.Sum(d.ChildID, f => f
							.OrderBy(d.ChildID)
							.RowsBetween.ValuePreceding(g.Count() - 1).And.CurrentRow)
					)
					.First(),
					RangeFrame = (
						from d in db.Child
						where d.ParentID == g.Key
						orderby d.ChildID descending
						select Sql.Window.Sum(d.ChildID, f => f
							.OrderBy(d.ChildID * g.Count())
							.RangeBetween.ValuePreceding(2).And.CurrentRow)
					)
					.First(),
				};

			var expected = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					g.Key,
					Partitioned = g.Count(c => c.ChildID % 10 < g.Count() == g.Min(m => m.ChildID) % 10 < g.Count()),
					LagDefault  = g.Count(),
					Filtered    = g.Count(c => c.ChildID % 10 < g.Count()),
					RowsFrame   = g.Sum(c => c.ChildID),
					RangeFrame  = g
						.Where(c => (g.Max(m => m.ChildID) - c.ChildID) * g.Count() <= 2)
						.Sum(c => c.ChildID),
				})
				.OrderBy(r => r.Key);

			query
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite: a window reads a column of the outer table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsOuterTableColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Number = (
						from d in db.Child
						where d.ParentID == p.ParentID
						orderby d.ChildID
						select Sql.Window.RowNumber(f => f
							.OrderBy(d.ChildID % p.ParentID)
							.ThenBy(d.ChildID))
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new { p.ParentID, Number = ExpectedFirstChildNumber(p.ParentID) })
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite, with a CTE as the outer source.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsOuterCteColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.AsCte()
				select new
				{
					p.ParentID,
					Number = (
						from d in db.Child
						where d.ParentID == p.ParentID
						orderby d.ChildID
						select Sql.Window.RowNumber(f => f
							.OrderBy(d.ChildID % p.ParentID)
							.ThenBy(d.ChildID))
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new { p.ParentID, Number = ExpectedFirstChildNumber(p.ParentID) })
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite, with the window written as a Sql.Expression.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void ExpressionWindowReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Number = (
						from d in db.Child
						where d.ParentID == p.ParentID
						orderby d.ChildID
						select RowNumberBy(d.ChildID % p.ParentID)
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new { p.ParentID, Number = ExpectedFirstChildNumber(p.ParentID) })
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite, inside an INNER and a LEFT LATERAL body.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowInLateralJoinReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var inner =
				from p in db.Parent
				from x in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new
					{
						c.ChildID,
						Number = Sql.Window.RowNumber(f => f
							.OrderBy(c.ChildID % p.ParentID)
							.ThenBy(c.ChildID)),
					})
				select new { p.ParentID, x.ChildID, x.Number };

			var left =
				from p in db.Parent
				from x in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new
					{
						c.ChildID,
						Number = Sql.Window.RowNumber(f => f
							.OrderBy(c.ChildID % p.ParentID)
							.ThenBy(c.ChildID)),
					})
					.DefaultIfEmpty()
				select new { p.ParentID, ChildID = (int?)x.ChildID, Number = (long?)x.Number };

			var expectedInner = Child
				.Select(c => new { c.ParentID, c.ChildID, Number = ExpectedChildNumber(c) })
				.OrderBy(r => r.ChildID)
				.ToList();

			var expectedLeft = expectedInner
				.Select(r => new { r.ParentID, ChildID = (int?)r.ChildID, Number = (long?)r.Number })
				.Concat(Parent
					.Where(p => Child.All(c => c.ParentID != p.ParentID))
					.Select(p => new { p.ParentID, ChildID = (int?)null, Number = (long?)null }))
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID);

			inner
				.ToList()
				.OrderBy(r => r.ChildID)
				.ShouldBe(expectedInner);

			left
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedLeft);
		}

		// The DuckDB rewrite: the window stands only in the subquery's ORDER BY.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowInSubqueryOrderByReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					First = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => Sql.Window.RowNumber(f => f
							.OrderBy(c.ChildID % p.ParentID)
							.ThenBy(c.ChildID)))
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					First = Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID % p.ParentID)
						.ThenBy(c => c.ChildID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault(),
				})
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite, inside EXISTS.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowInExistsReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new
					{
						c.ChildID,
						Number = Sql.Window.RowNumber(f => f
							.OrderBy(c.ChildID % p.ParentID)
							.ThenBy(c.ChildID)),
					})
					.Any(x => x.Number == 1 && x.ChildID % 10 != 1))
				.Select(p => p.ParentID);

			var expected = Child
				.Where(c => ExpectedChildNumber(c) == 1 && c.ChildID % 10 != 1)
				.Select(c => c.ParentID)
				.OrderBy(id => id);

			query
				.ToList()
				.OrderBy(id => id)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite, inside the first and the second leg of a Concat.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowInSetOperationLegReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					InFirstLeg = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (long?)(Sql.Window.RowNumber(f => f
							.OrderBy(c.ChildID % p.ParentID)
							.ThenBy(c.ChildID)) * 100 + c.ChildID))
						.Concat(db.Child
							.Where(c => c.ParentID == p.ParentID + 1)
							.Select(c => (long?)c.ChildID))
						.Max(),
					InSecondLeg = db.Child
						.Where(c => c.ParentID == p.ParentID + 1)
						.Select(c => (long?)c.ChildID)
						.Concat(db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Select(c => (long?)(Sql.Window.RowNumber(f => f
								.OrderBy(c.ChildID % p.ParentID)
								.ThenBy(c.ChildID)) * 100 + c.ChildID)))
						.Max(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Max = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (long?)(ExpectedChildNumber(c) * 100 + c.ChildID))
						.Concat(Child
							.Where(c => c.ParentID == p.ParentID + 1)
							.Select(c => (long?)c.ChildID))
						.Max(),
				})
				.Select(r => new { r.ParentID, InFirstLeg = r.Max, InSecondLeg = r.Max })
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite: the window reads a column two query levels up, and windows on two levels, where the inner one reads
		// the table that the outer rewrite moved.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsColumnTwoLevelsUp([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					InnerWindow = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => db.GrandChild
							.Where(gc => gc.ChildID == c.ChildID)
							.OrderBy(gc => gc.GrandChildID)
							.Select(gc => (long?)Sql.Window.RowNumber(f => f
								.OrderBy(gc.GrandChildID % p.ParentID)
								.ThenBy(gc.GrandChildID)))
							.FirstOrDefault())
						.Max(),
					BothWindows = (
						from c in db.Child
						where c.ParentID == p.ParentID
						orderby c.ChildID
						select Sql.Window.RowNumber(f => f
							.OrderBy(c.ChildID % p.ParentID)
							.ThenBy(c.ChildID)) * 1000
							+ (
								from gc in db.GrandChild
								where gc.ChildID == c.ChildID
								orderby gc.GrandChildID descending
								select Sql.Window.Sum(c.ChildID + p.ParentID, f => f.OrderBy(gc.GrandChildID))
							)
							.FirstOrDefault()
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					InnerWindow = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => GrandChild
							.Where(gc => gc.ChildID == c.ChildID)
							.ToList())
						.Where(gcs => gcs.Count > 0)
						.Select(gcs => (long?)gcs
							.OrderBy(gc => gc.GrandChildID % p.ParentID)
							.ThenBy(gc => gc.GrandChildID)
							.TakeWhile(gc => gc.GrandChildID != gcs.Min(m => m.GrandChildID))
							.Count() + 1)
						.Max(),
					BothWindows = Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => ExpectedChildNumber(c) * 1000 + GrandChild.Count(gc => gc.ChildID == c.ChildID) * (c.ChildID + p.ParentID))
						.FirstOrDefault(),
				})
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite, under DISTINCT in a scalar subquery and in a LATERAL body.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowUnderDistinctReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var counts =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Count = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => Sql.Window.Sum(c.ChildID, f => f.PartitionBy(c.ChildID % 10 < p.ParentID ? 1 : 0)))
						.Distinct()
						.Count(),
				};

			var sums =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new { Sum = Sql.Window.Sum(c.ChildID, f => f.PartitionBy(c.ChildID % 10 < p.ParentID ? 1 : 0)) })
					.Distinct()
				select new { p.ParentID, r.Sum };

			var expectedSums = Child
				.GroupBy(c => new { c.ParentID, IsBelow = c.ChildID % 10 < c.ParentID })
				.Select(g => new { g.Key.ParentID, Sum = g.Sum(c => c.ChildID) })
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.Sum)
				.ToList();

			var expectedCounts = Parent
				.Select(p => new { p.ParentID, Count = expectedSums.Count(r => r.ParentID == p.ParentID) })
				.OrderBy(r => r.ParentID);

			counts
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedCounts);

			sums
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.Sum)
				.ShouldBe(expectedSums);
		}

		// The DuckDB rewrite: an UPDATE setter whose window reads the updated table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowInUpdateSetterReadsTargetColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable("ParentCopy", Parent.Select(p => new Parent { ParentID = p.ParentID, Value1 = p.Value1 }));

			parents
				.Set(
					p => p.Value1,
					p => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => (int?)Sql.Window.RowNumber(f => f
							.OrderBy(c.ChildID % p.ParentID)
							.ThenBy(c.ChildID)))
						.FirstOrDefault())
				.Update();

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Value1 = Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => (int?)ExpectedChildNumber(c))
						.FirstOrDefault(),
				})
				.OrderBy(p => p.ParentID);

			parents
				.OrderBy(p => p.ParentID)
				.Select(p => new { p.ParentID, p.Value1 })
				.ToList()
				.ShouldBe(expected);
		}

		// Both DuckDB rewrites in one subquery: the LEFT JOIN condition and the window read the outer query.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowBesideRewrittenLeftJoinReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from c in db.Child.Where(c => c.ParentID == p.ParentID)
						from g in db.GrandChild.LeftJoin(g => g.ChildID == c.ChildID && g.ParentID == p.Value1)
						select Sql.Window.Sum(c.ChildID * p.ParentID + (g.GrandChildID ?? -1), f => f)
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Sum = (
						from c in Child.Where(c => c.ParentID == p.ParentID)
						from g in GrandChild
							.Where(g => g.ChildID == c.ChildID && g.ParentID == p.Value1)
							.DefaultIfEmpty()
						select c.ChildID * p.ParentID + (g?.GrandChildID ?? -1)
					)
					.Sum(),
				})
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite over a grouped source: a local and an outer COUNT(*) in one window, and a window over ROLLUP rows.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowOverGroupedSourceReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var counts =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Sum = (
						from d in db.GrandChild
						where d.ParentID == g.Key
						group d by d.ParentID into dg
						orderby dg.Key
						select Sql.Window.Sum(dg.Count() * 100 + g.Count(), f => f.OrderBy(dg.Key))
					)
					.FirstOrDefault(),
				};

			var rollup =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Rows = (
						from d in db.GrandChild
						where d.ParentID == p.ParentID
						group d by Sql.GroupBy.Rollup(new { d.ChildID }) into dg
						select Sql.Window.RowNumber(f => f
							.OrderBy(dg.Count() % p.ParentID)
							.ThenBy(dg.Key.ChildID))
					)
					.Max(),
				};

			var expectedCounts = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					g.Key,
					Sum = GrandChild
						.Where(d => d.ParentID == g.Key)
						.GroupBy(d => d.ParentID)
						.Select(dg => dg.Count() * 100 + g.Count())
						.FirstOrDefault(),
				})
				.OrderBy(r => r.Key);

			var expectedRollup = Parent
				.Select(p => new { p.ParentID, Rows = ExpectedGroups(p.ParentID).Count + 1L })
				.OrderBy(r => r.ParentID);

			counts
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expectedCounts);

			rollup
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedRollup);
		}

		// The DuckDB rewrite at the level of a GROUP BY: the moved column joins the grouping keys, HAVING reads it too.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowBesideGroupByReadsOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var grouped =
				from p in db.Parent
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => gc.ChildID)
					.Select(g => new
					{
						g.Key,
						Count  = g.Count(),
						Groups = Sql.Window.Count(w => w.PartitionBy(p.ParentID)),
					})
				select new { p.ParentID, r.Key, r.Count, r.Groups };

			var filtered =
				from p in db.Parent
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => gc.ChildID)
					.Having(g => g.Count() >= p.ParentID)
					.Select(g => new
					{
						g.Key,
						Count = g.Count(),
						Sum   = Sql.Window.Sum(p.ParentID, w => w.PartitionBy(p.Value1)),
					})
				select new { p.ParentID, r.Key, r.Count, r.Sum };

			var expectedGrouped =
				from p in Parent
				let groups = ExpectedGroups(p.ParentID)
				from g in groups
				orderby g.Key
				select new { p.ParentID, g.Key, Count = g.Count(), Groups = groups.Count };

			var expectedFiltered =
				from p in Parent
				let groups = ExpectedGroups(p.ParentID)
				from g in groups
				where g.Count() >= p.ParentID
				orderby g.Key
				select new
				{
					p.ParentID,
					g.Key,
					Count = g.Count(),
					Sum   = groups.Count(o => o.Count() >= p.ParentID) * p.ParentID,
				};

			grouped
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expectedGrouped);

			filtered
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expectedFiltered);
		}

		// The DuckDB rewrite: equal aggregates of two sources stay two columns, a local with an outer one and two local ones.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsEqualAggregatesOfDifferentSources([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var children =
				from c in db.Child
				group c by c.ParentID into g
				select new { g.Key, Sum = g.Sum(c => 1) };

			var grandChildren =
				from gc in db.GrandChild
				group gc by gc.ParentID into g
				select new { g.Key, Sum = g.Sum(gc => 1) };

			var localAndOuter =
				from c in children
				select new
				{
					c.Key,
					Sum = (
						from d in grandChildren
						where d.Key == c.Key
						orderby d.Key
						select Sql.Window.Sum(d.Sum * 100 + c.Sum, f => f.OrderBy(d.Key))
					)
					.FirstOrDefault(),
				};

			var twoLocal =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Sum = (
						from d in children
						join e in grandChildren on d.Key equals e.Key
						where d.Key == p.ParentID
						orderby d.Key
						select Sql.Window.Sum(d.Sum * 100 + e.Sum + p.ParentID * 10000, f => f.OrderBy(d.Key))
					)
					.FirstOrDefault(),
				};

			var expectedLocalAndOuter = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					g.Key,
					Sum = GrandChild.Any(gc => gc.ParentID == g.Key)
						? GrandChild.Count(gc => gc.ParentID == g.Key) * 100 + g.Count()
						: 0,
				})
				.OrderBy(r => r.Key);

			var expectedTwoLocal = Parent
				.Select(p => new
				{
					p.ParentID,
					Sum = GrandChild.Any(gc => gc.ParentID == p.ParentID)
						? Child.Count(c => c.ParentID == p.ParentID) * 100 + GrandChild.Count(gc => gc.ParentID == p.ParentID) + p.ParentID * 10000
						: 0,
				})
				.OrderBy(r => r.ParentID);

			localAndOuter
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expectedLocalAndOuter);

			twoLocal
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedTwoLocal);
		}

		// DuckDB binds an outer column that is a key of the query's ROLLUP as a grouping key and runs the query: the rewrite leaves it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsOuterRollupKey([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var tableKey =
				from p in db.Parent
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => Sql.GroupBy.Rollup(new { gc.ChildID, p.ParentID }))
					.Select(g => new
					{
						g.Key.ChildID,
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(g.Key.ParentID)),
					})
				select new { p.ParentID, r.ChildID, r.Count, r.Rows };

			var nullableKey =
				from p in db.Parent
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => Sql.GroupBy.Rollup(new { gc.ChildID, p.Value1 }))
					.Select(g => new
					{
						g.Key.ChildID,
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(g.Key.Value1)),
					})
				select new { p.ParentID, r.ChildID, r.Count, r.Rows };

			var cteKey =
				from p in db.Parent.AsCte()
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => Sql.GroupBy.Rollup(new { gc.ChildID, p.ParentID }))
					.Select(g => new
					{
						g.Key.ChildID,
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(g.Key.ParentID)),
					})
				select new { p.ParentID, r.ChildID, r.Count, r.Rows };

			var aggregateKey =
				from c in db.Child
					.GroupBy(c => c.ParentID)
					.Select(g => new { g.Key, Count = g.Count() })
				from r in db.GrandChild
					.Where(gc => gc.ParentID == c.Key)
					.GroupBy(gc => Sql.GroupBy.Rollup(new { gc.ChildID, c.Count }))
					.Select(g => new
					{
						g.Key.ChildID,
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(g.Key.Count)),
					})
				select new { ParentID = c.Key, r.ChildID, r.Count, r.Rows };

			// ROLLUP (ChildID, key) returns two rows per child, one with the key and one with NULL, and the total with NULL.
			var childRows =
				from p in Parent
				let groups = ExpectedGroups(p.ParentID)
				from g in groups
				from nullKeyRow in new[] { 0, 1 }
				select new { p.ParentID, ChildID = g.Key, Count = g.Count(), Rows = groups.Count + nullKeyRow };

			var totalRows =
				from p in Parent
				let groups = ExpectedGroups(p.ParentID)
				select new { p.ParentID, ChildID = (int?)null, Count = groups.Sum(g => g.Count()), Rows = groups.Count + 1 };

			var expected = childRows
				.Concat(totalRows)
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ThenBy(r => r.Rows)
				.ToList();

			// Where the parent's Value1 is NULL, all rows share one partition.
			var expectedNullable = expected
				.Select(r => Parent.Single(p => p.ParentID == r.ParentID).Value1 == null
					? new { r.ParentID, r.ChildID, r.Count, Rows = expected.Count(o => o.ParentID == r.ParentID) }
					: r);

			tableKey
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ThenBy(r => r.Rows)
				.ShouldBe(expected);

			cteKey
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ThenBy(r => r.Rows)
				.ShouldBe(expected);

			aggregateKey
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ThenBy(r => r.Rows)
				.ShouldBe(expected.Where(r => Child.Any(c => c.ParentID == r.ParentID)));

			nullableKey
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ThenBy(r => r.Rows)
				.ShouldBe(expectedNullable);
		}

		// DuckDB runs these as well: the outer column is a key of a CUBE and of GROUPING SETS.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsOuterCubeAndGroupingSetsKey([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var cube =
				from p in db.Parent
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => Sql.GroupBy.Cube(new { gc.ChildID, p.ParentID }))
					.Select(g => new
					{
						g.Key.ChildID,
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(g.Key.ParentID)),
					})
				select new { p.ParentID, r.ChildID, r.Count, r.Rows };

			var groupingSets =
				from p in db.Parent
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => Sql.GroupBy.GroupingSets(new { Set1 = new { gc.ChildID, p.ParentID }, Set2 = new { gc.ChildID } }))
					.Select(g => new
					{
						g.Key.Set1.ChildID,
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(g.Key.Set1.ParentID)),
					})
				select new { p.ParentID, r.ChildID, r.Count, r.Rows };

			// Each child has a row with the parent's key and one with NULL.
			var childRows = (
				from p in Parent
				let groups = ExpectedGroups(p.ParentID)
				from g in groups
				from keyRow in new[] { true, false }
				orderby g.Key
				select new { p.ParentID, ChildID = g.Key, Count = g.Count(), Rows = groups.Count }
			)
			.ToList();

			// The CUBE adds a subtotal of the parent's key and the grand total, one row to each of the two partitions. A parent
			// without rows has the grand total only.
			var totalRows =
				from p in Parent
				let groups = ExpectedGroups(p.ParentID)
				from keyRow in groups.Count > 0 ? new[] { true, false } : new[] { false }
				select new { p.ParentID, ChildID = (int?)null, Count = groups.Sum(g => g.Count()), Rows = groups.Count + 1 };

			var expectedCube = childRows
				.Select(r => new { r.ParentID, r.ChildID, r.Count, Rows = r.Rows + 1 })
				.Concat(totalRows)
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID);

			cube
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedCube);

			groupingSets
				.ToList()
				.OrderBy(r => r.ChildID)
				.ShouldBe(childRows);
		}

		// An outer column among plain grouping keys stays, alone in the window and beside an outer column that moves.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsOuterGroupingKey([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var keyOnly =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Max = db.GrandChild
						.Where(gc => gc.ParentID == p.ParentID)
						.GroupBy(gc => new { gc.ChildID, p.ParentID })
						.Select(g => (int?)(Sql.Window.Count(w => w.PartitionBy(g.Key.ParentID)) * 100 + g.Count()))
						.Max(),
				};

			var keyAndMoved =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Max = db.GrandChild
						.Where(gc => gc.ParentID == p.ParentID)
						.GroupBy(gc => new { gc.ChildID, p.ParentID })
						.Select(g => (int?)(Sql.Window.Sum((p.Value1 ?? 7) + g.Key.ParentID, w => w.OrderBy(g.Key.ChildID)) * 100 + g.Count()))
						.Max(),
				};

			var expectedKeyOnly = Parent
				.Select(p => new
				{
					p.ParentID,
					Max = ExpectedGroups(p.ParentID)
						.Select(g => (int?)(ExpectedGroups(p.ParentID).Count * 100 + g.Count()))
						.Max(),
				})
				.OrderBy(r => r.ParentID);

			var expectedKeyAndMoved = Parent
				.Select(p => new
				{
					p.ParentID,
					Max = ExpectedGroups(p.ParentID)
						.Select(g => (int?)(ExpectedGroups(p.ParentID).Count * ((p.Value1 ?? 7) + p.ParentID) * 100 + g.Count()))
						.Max(),
				})
				.OrderBy(r => r.ParentID);

			keyOnly
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedKeyOnly);

			keyAndMoved
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedKeyAndMoved);

			var keyOnlySql     = keyOnly.ToSqlQuery().Sql;
			var keyAndMovedSql = keyAndMoved.ToSqlQuery().Sql;

			keyOnlySql.ShouldContain("(PARTITION BY p.ParentID)");
			keyAndMovedSql.ShouldContain("+ p.ParentID) OVER");
		}

		// DuckDB runs an outer column inside an aggregate that the window reads: the rewrite leaves it, also beside a column that moves.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowOverAggregateOfOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var aggregateOnly =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Max = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.GroupBy(c => c.ChildID)
						.Select(g => (int?)SumOver(g.Sum(c => c.ChildID * p.ParentID)))
						.Max(),
				};

			var aggregateAndMoved =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Max = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.GroupBy(c => c.ChildID)
						.Select(g => (int?)SumOver(g.Sum(c => c.ChildID * p.ParentID), g.Key % p.ParentID))
						.Max(),
				};

			var expectedAggregateOnly = Parent
				.Select(p => new
				{
					p.ParentID,
					Max = Child.Any(c => c.ParentID == p.ParentID)
						? Child.Sum(c => c.ParentID == p.ParentID ? c.ChildID * p.ParentID : 0)
						: (int?)null,
				})
				.OrderBy(r => r.ParentID);

			var expectedAggregateAndMoved = Parent
				.Select(p => new
				{
					p.ParentID,
					Max = Child
						.Where(c => c.ParentID == p.ParentID)
						.GroupBy(c => c.ChildID % p.ParentID)
						.Select(g => (int?)g.Sum(c => c.ChildID * p.ParentID))
						.Max(),
				})
				.OrderBy(r => r.ParentID);

			aggregateOnly
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedAggregateOnly);

			aggregateAndMoved
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedAggregateAndMoved);

			var aggregateOnlySql     = aggregateOnly.ToSqlQuery().Sql;
			var aggregateAndMovedSql = aggregateAndMoved.ToSqlQuery().Sql;

			aggregateOnlySql.ShouldContain("* p.ParentID)) OVER ()");
			aggregateAndMovedSql.ShouldContain("* p.ParentID)) OVER (PARTITION BY");
		}

		// StdDev is flagged as a window function although it has no OVER here. It is an aggregate, alone and inside a window,
		// so its outer column stays.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void StatisticalAggregateOfOuterColumnStays([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var alone =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Max = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.GroupBy(c => c.ParentID)
						.Select(g => g.StdDev(c => c.ChildID * p.ParentID))
						.Max(),
				};

			var inWindow =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Max = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.GroupBy(c => c.ParentID)
						.Select(g => MaxOver(g.StdDev(c => c.ChildID * p.ParentID)))
						.Max(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Max = SampleDeviation(Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID * p.ParentID)
						.ToList()),
				})
				.OrderBy(r => r.ParentID)
				.ToList();

			foreach (var query in new[] { alone, inWindow })
			{
				query
					.ToList()
					.OrderBy(r => r.ParentID)
					.Select(r => new { r.ParentID, Max = r.Max == null ? (double?)null : Math.Round(r.Max.Value, 6) })
					.ShouldBe(expected);
			}

			var aloneSql    = alone.ToSqlQuery().Sql;
			var inWindowSql = inWindow.ToSqlQuery().Sql;

			aloneSql.ShouldContain("STDDEV((g_1.ChildID * p.ParentID))");
			inWindowSql.ShouldContain("STDDEV((g_1.ChildID * p.ParentID))) OVER ()");

			static double? SampleDeviation(List<int> values)
			{
				if (values.Count < 2)
					return null;

				var average = values.Average();

				return Math.Round(Math.Sqrt(values.Sum(v => (v - average) * (v - average)) / (values.Count - 1)), 6);
			}
		}

		// DuckDB keeps refusing a window beside ROLLUP that reads an outer column outside the keys: one more key would add subtotals.
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = WindowInLateralJoinError)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowBesideRollupReadsOuterColumnStaysRefused([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.GrandChild
					.Where(gc => gc.ParentID == p.ParentID)
					.GroupBy(gc => Sql.GroupBy.Rollup(new { gc.ChildID }))
					.Select(g => new
					{
						g.Key.ChildID,
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(p.ParentID)),
					})
				select new { p.ParentID, r.ChildID, r.Count, r.Rows };

			query.ToList();
		}

		// DuckDB keeps refusing a window beside an aggregate without GROUP BY: a key would drop the one row of an empty input.
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = WindowInLateralJoinError)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowBesidePlainAggregateReadsOuterColumnStaysRefused([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => 1)
					.Select(g => new
					{
						Count = g.Count(),
						Rows  = Sql.Window.Count(w => w.PartitionBy(p.ParentID)),
					})
				select new { p.ParentID, r.Count, r.Rows };

			query.ToList();
		}

		// The same with the aggregate only in HAVING.
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = WindowInLateralJoinError)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowBesideHavingAggregateReadsOuterColumnStaysRefused([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => 1)
					.Having(g => g.Count() > 1)
					.Select(g => new
					{
						Rows = Sql.Window.Count(w => w.PartitionBy(p.ParentID)),
					})
				select new { p.ParentID, r.Rows };

			query.ToList();
		}

		// DuckDB runs a window whose outer column sits in a nested subquery: the rewrite leaves it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowReadsOuterColumnInNestedSubquery([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Number = (
						from d in db.Child
						where d.ParentID == p.ParentID
						orderby d.ChildID descending
						select Sql.Window.RowNumber(f => f
							.OrderBy(d.ChildID % (db.GrandChild.Count(gc => gc.ParentID == p.ParentID) + 1))
							.ThenBy(d.ChildID))
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Number = Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID % (GrandChild.Count(gc => gc.ParentID == p.ParentID) + 1))
						.ThenBy(c => c.ChildID)
						.Select((c, i) => new { c.ChildID, Number = i + 1L })
						.OrderByDescending(r => r.ChildID)
						.Select(r => r.Number)
						.FirstOrDefault(),
				})
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);

			var sql = query.ToSqlQuery().Sql;

			sql.ShouldContain("gc.ParentID = p.ParentID");
		}

		// The DuckDB rewrite moves only what the window reads: the same outer column beside the window stays.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void OuterColumnBesideWindowStays([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Number = (
						from d in db.Child
						where d.ParentID == p.ParentID
						orderby d.ChildID
						select Sql.Window.RowNumber(f => f
							.OrderBy(d.ChildID % p.ParentID)
							.ThenBy(d.ChildID)) * 1000 + p.ParentID
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Number = Child.Any(c => c.ParentID == p.ParentID)
						? ExpectedFirstChildNumber(p.ParentID) * 1000 + p.ParentID
						: 0,
				})
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);

			var sql = query.ToSqlQuery().Sql;

			sql.ShouldContain("* 1000 + p.ParentID");
		}

		// The DuckDB rewrite: subqueries beside the window and inside it follow the table that it moved.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void SubqueriesOfRewrittenWindowQueryReadItsTable([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					BesideWindow = (
						from d in db.Child
						where d.ParentID == p.ParentID
						orderby d.ChildID
						select Sql.Window.RowNumber(f => f
							.OrderBy(d.ChildID % p.ParentID)
							.ThenBy(d.ChildID)) * 100
							+ db.GrandChild.Count(gc => gc.ChildID == d.ChildID)
					)
					.FirstOrDefault(),
					InsideWindow = (
						from d in db.Child
						where d.ParentID == p.ParentID
						orderby d.ChildID
						select Sql.Window.Sum(
							db.GrandChild.Count(gc => gc.ChildID == d.ChildID && gc.ParentID == p.ParentID) * 1000 + p.ParentID,
							f => f.OrderBy(d.ChildID))
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					BesideWindow = Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => ExpectedChildNumber(c) * 100 + GrandChild.Count(gc => gc.ChildID == c.ChildID))
						.FirstOrDefault(),
					InsideWindow = Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => GrandChild.Count(gc => gc.ChildID == c.ChildID && gc.ParentID == p.ParentID) * 1000 + p.ParentID)
						.FirstOrDefault(),
				})
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The DuckDB rewrite: the moved column stays nullable, so comparisons with its NULL keep the C# result.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		public void WindowComparesNullOuterColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					NotEqual = (
						from d in db.Child
						select Sql.Window.Count(f => f.Filter(d.ChildID != p.Value1))
					)
					.FirstOrDefault(),
					Equal = (
						from d in db.Parent
						select Sql.Window.Count(f => f.Filter(d.ParentID == p.Value1))
					)
					.FirstOrDefault(),
					NullableNotEqual = (
						from d in db.Parent
						select Sql.Window.Count(f => f.Filter(d.Value1 != p.Value1))
					)
					.FirstOrDefault(),
				};

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					NotEqual         = Child .Count(d => d.ChildID  != p.Value1),
					Equal            = Parent.Count(d => d.ParentID == p.Value1),
					NullableNotEqual = Parent.Count(d => d.Value1   != p.Value1),
				})
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		[Sql.Expression("ROW_NUMBER() OVER (ORDER BY {0})", IsWindowFunction = true, ServerSideOnly = true)]
		static long RowNumberBy(int value) => throw new ServerSideOnlyException(nameof(RowNumberBy));

		[Sql.Expression("SUM({0}) OVER ()", IsWindowFunction = true, ServerSideOnly = true)]
		static int SumOver(int value) => throw new ServerSideOnlyException(nameof(SumOver));

		[Sql.Expression("SUM({0}) OVER (PARTITION BY {1})", IsWindowFunction = true, ServerSideOnly = true)]
		static int SumOver(int value, int partition) => throw new ServerSideOnlyException(nameof(SumOver));

		[Sql.Expression("MAX({0}) OVER ()", IsWindowFunction = true, ServerSideOnly = true)]
		static double? MaxOver(double? value) => throw new ServerSideOnlyException(nameof(MaxOver));

		// The child's number among its parent's children in the order of ChildID % ParentID, then ChildID.
		long ExpectedChildNumber(Child child)
		{
			return Child
				.Where(c => c.ParentID == child.ParentID)
				.OrderBy(c => c.ChildID % c.ParentID)
				.ThenBy(c => c.ChildID)
				.TakeWhile(c => c.ChildID != child.ChildID)
				.LongCount() + 1;
		}

		// The number of the parent's first child, 0 without children.
		long ExpectedFirstChildNumber(int parentID)
		{
			return Child
				.Where(c => c.ParentID == parentID)
				.OrderBy(c => c.ChildID)
				.Select(ExpectedChildNumber)
				.FirstOrDefault();
		}

		// The parent's grandchildren by child.
		List<IGrouping<int?, GrandChild>> ExpectedGroups(int parentID)
		{
			return GrandChild
				.Where(gc => gc.ParentID == parentID)
				.GroupBy(gc => gc.ChildID)
				.ToList();
		}
	}
}
