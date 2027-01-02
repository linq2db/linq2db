using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class GroupByTests : TestBase
	{
		[Test]
		public void Simple1([DataSources] string context)
		{
			using var db = GetDataContext(context, options => options.UseGuardGrouping(false));
			db.BeginTransaction();

			var q =
				from ch in db.Child
				group ch by ch.ParentID;

			var list = q.ToList().Where(n => n.Key < 6).OrderBy(n => n.Key).ToList();

			Assert.That(list, Has.Count.EqualTo(4));

			for (var i = 0; i < list.Count; i++)
			{
				var values = list[i].OrderBy(c => c.ChildID).ToList();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(list[i].Key, Is.EqualTo(i + 1));
					Assert.That(values, Has.Count.EqualTo(i + 1));
				}

				for (var j = 0; j < values.Count; j++)
					Assert.That(values[j].ChildID, Is.EqualTo((i + 1) * 10 + j + 1));
			}
		}

		[Test]
		public void Simple2([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context).UseGuardGrouping(false));
			var q =
				from ch in db.GrandChild
				group ch by new { ch.ParentID, ch.ChildID };

			var list = q.ToList();

			Assert.That(list, Has.Count.EqualTo(8));
			Assert.That(list.OrderBy(c => c.Key.ParentID).First().ToList(), Is.Not.Empty);
		}

		[Test]
		public void Simple3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
				from ch in db.Child
				group ch by ch.ParentID into g
				select g.Key;

			var list = q.ToList().Where(n => n < 6).OrderBy(n => n).ToList();

			Assert.That(list, Has.Count.EqualTo(4));
			for (var i = 0; i < list.Count; i++) Assert.That(list[i], Is.EqualTo(i + 1));
		}

		[Test]
		public void Simple4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
				from ch in db.Child
				group ch by ch.ParentID into g
				orderby g.Key
				select g.Key;

			var list = q.ToList().Where(n => n < 6).ToList();

			Assert.That(list, Has.Count.EqualTo(4));
			for (var i = 0; i < list.Count; i++) Assert.That(list[i], Is.EqualTo(i + 1));
		}

		[Test]
		public void Simple5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in GrandChild
				group ch by new { ch.ParentID, ch.ChildID } into g
				group g by new { g.Key.ParentID } into g
				select g.Key,

				from ch in db.GrandChild
				group ch by new { ch.ParentID, ch.ChildID } into g
				group g by new { g.Key.ParentID } into g
				select g.Key
			);
		}

		[Test]
		public void Simple6([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context).UseGuardGrouping(false));
			var q    = db.GrandChild.GroupBy(ch => new { ch.ParentID, ch.ChildID }, ch => ch.GrandChildID);
			var list = q.ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(list[0].Count(), Is.Not.Zero);
				Assert.That(list, Has.Count.EqualTo(8));
			}
		}

		[Test]
		public void Simple7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = db.GrandChild
				.GroupBy(ch => new { ch.ParentID, ch.ChildID }, ch => ch.GrandChildID)
				.Select (gr => new { gr.Key.ParentID, gr.Key.ChildID });

			var list = q.ToList();
			Assert.That(list, Has.Count.EqualTo(8));
		}

		[Test]
		public void Simple8([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var q = db.GrandChild.GroupBy(ch => new { ch.ParentID, ch.ChildID }, (g,ch) => g.ChildID);

			var list = q.ToList();
			Assert.That(list, Has.Count.EqualTo(8));
		}

		[Test]
		public void Simple9([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var q    = db.GrandChild.GroupBy(ch => new { ch.ParentID, ch.ChildID }, ch => ch.GrandChildID,  (g,ch) => g.ChildID);
			var list = q.ToList();

			Assert.That(list, Has.Count.EqualTo(8));
		}

		[Test]
		public void Simple10([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var expected = (from ch in    Child group ch by ch.ParentID into g select g).ToList().OrderBy(p => p.Key).ToList();
			var result   = (from ch in db.Child group ch by ch.ParentID into g select g).ToList().OrderBy(p => p.Key).ToList();

			AreEqual(expected[0], result[0]);
			AreEqual(expected.Select(p => p.Key), result.Select(p => p.Key));
			AreEqual(expected[0].ToList(), result[0].ToList());
		}

		[Test]
		public void Simple11([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context).UseGuardGrouping(false));
			var q1 = GrandChild
				.GroupBy(ch => new { ParentID = ch.ParentID + 1, ch.ChildID }, ch => ch.ChildID);

			var q2 = db.GrandChild
				.GroupBy(ch => new { ParentID = ch.ParentID + 1, ch.ChildID }, ch => ch.ChildID);

			//var list1 = q1.AsEnumerable().OrderBy(_ => _.Key.ChildID).ToList();
			var list2 = q2.AsEnumerable().OrderBy(_ => _.Key.ChildID).ToList();

			// Assert.AreEqual(list1.Count,       list2.Count);
			// Assert.AreEqual(list1[0].ToList(), list2[0].ToList());
		}

		[Test]
		public void Simple12([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var q = db.GrandChild
					.GroupBy(ch => new { ParentID = ch.ParentID + 1, ch.ChildID }, (g,ch) => g.ChildID);

			var list = q.ToList();
			Assert.That(list, Has.Count.EqualTo(8));
		}

		[Test]
		public void Simple13([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var q = db.GrandChild
				.GroupBy(ch => new { ParentID = ch.ParentID + 1, ch.ChildID }, ch => ch.ChildID, (g,ch) => g.ChildID);

			var list = q.ToList();
			Assert.That(list, Has.Count.EqualTo(8));
		}

		[Test]
		public void Simple14([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				orderby p.ParentID
				select
					from c in p.Children
					group c by c.ParentID into g
					select g.Key,

				from p in db.Parent
				orderby p.ParentID
				select
					from c in p.Children
					group c by c.ParentID into g
					select g.Key
			);
		}

		[Test]
		public void MemberInit1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by new Child { ParentID = ch.ParentID } into g
				select g.Key,

				from ch in db.Child
				group ch by new Child { ParentID = ch.ParentID } into g
				select g.Key
			);
		}

		sealed class GroupByInfo
		{
			public GroupByInfo? Prev;
			public object?      Field;

			public override bool Equals(object? obj)
			{
				return Equals(obj as GroupByInfo);
			}

			public bool Equals(GroupByInfo? other)
			{
				if (ReferenceEquals(null, other)) return false;
				if (ReferenceEquals(this, other)) return true;
				return Equals(other.Prev, Prev) && Equals(other.Field, Field);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(Prev, Field);
			}
		}

		[Test]
		public void MemberInit2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by new GroupByInfo { Prev = new GroupByInfo { Field = ch.ParentID }, Field = ch.ChildID } into g
				select g.Key,

				from ch in db.Child
				group ch by new GroupByInfo { Prev = new GroupByInfo { Field = ch.ParentID }, Field = ch.ChildID } into g
				select g.Key, q => q.OrderBy(x => x.Prev!.Field).ThenBy(x => x.Field)
			);
		}

		[Test]
		public void MemberInit3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by new { Prev = new { Field = ch.ParentID }, Field = ch.ChildID } into g
				select g.Key,

				from ch in db.Child
				group ch by new { Prev = new { Field = ch.ParentID }, Field = ch.ChildID } into g
				select g.Key
			);
		}

		[Test]
		public void SubQuery1([DataSources] string context)
		{
			var n = 1;

			using var db = GetDataContext(context);
			AreEqual(
				from ch in
					from ch in Child select ch.ParentID + 1
				where ch + 1 > n
				group ch by ch into g
				select g.Key,

				from ch in
					from ch in db.Child select ch.ParentID + 1
				where ch > n
				group ch by ch into g
				select g.Key
			);
		}

		[Test]
		public void SubQuery2([DataSources] string context)
		{
			var n = 1;

			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				select new { ParentID = ch.ParentID + 1 } into ch
				where ch.ParentID > n
				group ch by ch into g
				select g.Key,

				from ch in db.Child
				select new { ParentID = ch.ParentID + 1 } into ch
				where ch.ParentID > n
				group ch by ch into g
				select g.Key
			);
		}

		[Test]
		public void SubQuery3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in
					from ch in Child
					select new { ch, n = ch.ChildID + 1 }
				group ch by ch.n into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _.ch.ParentID)
				},

				from ch in
					from ch in db.Child
					select new { ch, n = ch.ChildID + 1 }
				group ch by ch.n into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _.ch.ParentID)
				}
			);
		}

		[Test]
		public void SubQuery31([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in
					from ch in Child
					select new { ch, n = ch.ChildID + 1 }
				group ch.ch by ch.n into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _.ParentID)
				},

				from ch in
					from ch in db.Child
					select new { ch, n = ch.ChildID + 1 }
				group ch.ch by ch.n into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _.ParentID)
				}
			);
		}

		[Test]
		public void SubQuery32([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in
					from ch in Child
					select new { ch, n = ch.ChildID + 1 }
				group ch.ch.ParentID by ch.n into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _)
				},

				from ch in
					from ch in db.Child
					select new { ch, n = ch.ChildID + 1 }
				group ch.ch.ParentID by ch.n into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _)
				}
			);
		}

		[Test]
		public void SubQuery4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by new { n = ch.ChildID + 1 } into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _.ParentID)
				},

				from ch in db.Child
				group ch by new { n = ch.ChildID + 1 } into g
				select new
				{
					g.Key,
					Sum = g.Sum(_ => _.ParentID)
				}
			);
		}

		[Test]
		public void SubQuery5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				join p in Parent on ch.ParentID equals p.ParentID into pg
				from p in pg.DefaultIfEmpty()
				group ch by ch.ChildID into g
				select g.Sum(_ => _.ParentID),

				from ch in db.Child
				join p in db.Parent on ch.ParentID equals p.ParentID into pg
				from p in pg.DefaultIfEmpty()
				group ch by ch.ChildID into g
				select g.Sum(_ => _.ParentID)
			);
		}

		[Test]
		public void SubQuery6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				select new { ParentID = ch.ParentID + 1 } into ch
				group ch.ParentID by ch into g
				select g.Key,

				from ch in db.Child
				select new { ParentID = ch.ParentID + 1 } into ch
				group ch.ParentID by ch into g
				select g.Key
			);
		}

		[Test]
		public void SubQuery7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in
					from c in Child
					where c.ParentID == 1
					select c
				on p.ParentID equals c.ParentID into g
				from c in g.DefaultIfEmpty()
				group p by c == null ? 0 : c.ChildID into gg
				select new { gg.Key },

				from p in db.Parent
				join c in
					from c in db.Child
					where c.ParentID == 1
					select c
				on p.ParentID equals c.ParentID into g
				from c in g.DefaultIfEmpty()
				group p by c.ChildID into gg
				select new { gg.Key }
			);
		}

		[Test]
		public void Calculated1([DataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			db.BeginTransaction();

			var result =
				(
					from ch in db.Child
					group ch by ch.ParentID > 2 ? ch.ParentID > 3 ? "1" : "2" : "3"
					into g
					select g
				).ToList().OrderBy(p => p.Key).ToList();

			var expected =
				(
					from ch in Child
					group ch by ch.ParentID > 2 ? ch.ParentID > 3 ? "1" : "2" : "3"
					into g
					select g
				).ToList().OrderBy(p => p.Key).ToList();

			AreEqual(expected[0], result[0]);
			AreEqual(expected.Select(p => p.Key), result.Select(p => p.Key));
		}

		[Test]
		public void Calculated2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in
					from ch in
						from ch in Child
						group ch by ch.ParentID > 2 ? ch.ParentID > 3 ? "1" : "2" : "3"
					into g
						select g
					select ch.Key + "2"
				where p == "22"
				select p,

				from p in
					from ch in
						from ch in db.Child
						group ch by ch.ParentID > 2 ? ch.ParentID > 3 ? "1" : "2" : "3"
					into g
						select g
					select ch.Key + "2"
				where p == "22"
				select p
			);
		}

		[Test]
		public void GroupBy1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Child.GroupBy(ch => ch.ParentID).GroupBy(ch => ch).GroupBy(ch => ch).Select(p => p.Key.Key.Key),
				db.Child.GroupBy(ch => ch.ParentID).GroupBy(ch => ch).GroupBy(ch => ch).Select(p => p.Key.Key.Key)
			);
		}

		[Test]
		public void GroupBy2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID
				group p by new
				{
					ID = p.Value1 ?? c.ChildID
				} into gr
				select new
				{
					gr.Key.ID,
					ID1 = gr.Key.ID + 1,
				},

				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID
				group p by new
				{
					ID = p.Value1 ?? c.ChildID
				} into gr
				select new
				{
					gr.Key.ID,
					ID1 = gr.Key.ID + 1,
				}
			);
		}

		[Test]
		public void GroupBy3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID
				group p by p.Value1 ?? c.ChildID into gr
				select new
				{
					gr.Key
				},

				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID
				group p by p.Value1 ?? c.ChildID into gr
				select new
				{
					gr.Key
				}
			);
		}

		[Test]
		public void Sum1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select g.Sum(p => p.ChildID),

				from ch in db.Child
				group ch by ch.ParentID into g
				select g.Sum(p => p.ChildID)
			);
		}

		[Test]
		public void Sum2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select new { Sum = g.Sum(p => p.ChildID) },

				from ch in db.Child
				group ch by ch.ParentID into g
				select new { Sum = g.Sum(p => p.ChildID) }
			);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void Sum3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.Parent
				into g
				select g.Key.Children.Sum(p => p.ChildID),

				from ch in db.Child
				group ch by ch.Parent
				into g
				select g.Key.Children.Sum(p => p.ChildID)
			);
		}

		[Test]
		public void SumSubQuery1([DataSources] string context)
		{
			var n = 1;

			using var db = GetDataContext(context);
			AreEqual(
				from ch in
					from ch in Child select new { ParentID = ch.ParentID + 1, ch.ChildID }
				where ch.ParentID + 1 > n
				group ch by ch into g
				select g.Sum(p => p.ParentID - 3),

				from ch in
					from ch in db.Child select new { ParentID = ch.ParentID + 1, ch.ChildID }
				where ch.ParentID + 1 > n
				group ch by ch into g
				select g.Sum(p => p.ParentID - 3)
			);
		}

		[Test]
		public void GroupByMax([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child group ch.ParentID by ch.ChildID into g select new { Max = g.Max() },
				from ch in db.Child group ch.ParentID by ch.ChildID into g select new { Max = g.Max() }
			);
		}

		[Test]
		public void Aggregates1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select new
				{
					Cnt = g.Count(),
					Sum = g.Sum(c => c.ChildID),
					Min = g.Min(c => c.ChildID),
					Max = g.Max(c => c.ChildID),
					Avg = (int)g.Average(c => c.ChildID),
				},

				from ch in db.Child
				group ch by ch.ParentID into g
				select new
				{
					Cnt = g.Count(),
					Sum = g.Sum(c => c.ChildID),
					Min = g.Min(c => c.ChildID),
					Max = g.Max(c => c.ChildID),
					Avg = (int)g.Average(c => c.ChildID),
				}
			);
		}

		[Test]
		public void Aggregates2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select new
				{
					Sum = g.Select(c => c.ChildID).Sum(),
					Min = g.Select(c => c.ChildID).Min(),
					Max = g.Select(c => c.ChildID).Max(),
					Avg = (int)g.Select(c => c.ChildID).Average(),
					Cnt = g.Count()
				},
				from ch in db.Child
				group ch by ch.ParentID into g
				select new
				{
					Sum = g.Select(c => c.ChildID).Sum(),
					Min = g.Select(c => c.ChildID).Min(),
					Max = g.Select(c => c.ChildID).Max(),
					Avg = (int)g.Select(c => c.ChildID).Average(),
					Cnt = g.Count()
				}
			);
		}

		[Test]
		public void Aggregates3([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				where ch.ChildID > 30
				group ch by ch.ParentID into g
				select new
				{
					Cnt = g.Select(c => c.ChildID).Where(_ => _ > 30).Count(),
					Sum = g.Select(c => c.ChildID).Where(_ => _ > 30).Sum(),
					Min = g.Select(c => c.ChildID).Where(_ => _ > 30).Min(),
					Max = g.Select(c => c.ChildID).Where(_ => _ > 30).Max(),
					Avg = (int)g.Select(c => c.ChildID).Where(_ => _ > 30).Average(),
				},
				from ch in db.Child
				where ch.ChildID > 30
				group ch by ch.ParentID into g
				select new
				{
					Cnt = g.Select(c => c.ChildID).Where(_ => _ > 30).Count(),
					Sum = g.Select(c => c.ChildID).Where(_ => _ > 30).Sum(),
					Min = g.Select(c => c.ChildID).Where(_ => _ > 30).Min(),
					Max = g.Select(c => c.ChildID).Where(_ => _ > 30).Max(),
					Avg = (int)g.Select(c => c.ChildID).Where(_ => _ > 30).Average(),
				}
			);
		}

		[Test]
		public void Aggregates4([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select new
				{
					Count = g.Count(_ => _.ChildID > 30),
					Sum = g.Where(_ => _.ChildID > 30).Sum(c => c.ChildID),
				},
				from ch in db.Child
				group ch by ch.ParentID into g
				select new
				{
					Count = g.Count(_ => _.ChildID > 30),
					Sum = g.Where(_ => _.ChildID > 30).Sum(c => c.ChildID),
				}
			);
		}

		[Test]
		public void Aggregates5([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select new
				{
					Count1 = g.Count(c => c.ChildID > 30),
					Count2 = g.Select(c => c.ChildID).Where(_ => _ > 30).Count(),
					Count3 = g.Count()
				},
				from ch in db.Child
				group ch by ch.ParentID into g
				select new
				{
					Count1 = g.Count(c => c.ChildID > 30),
					Count2 = g.Select(c => c.ChildID).Where(_ => _ > 30).Count(),
					Count3 = g.Count()
				}
			);
		}

		class AggregationData
		{
			[PrimaryKey] public int Id { get; set; }
			public int GroupId { get; set; }
			public double? DataValue { get; set; }

			public static AggregationData[] Data = new[]
			{
				new AggregationData { Id = 1, GroupId = 1, DataValue = 1 },
				new AggregationData { Id = 2, GroupId = 1, DataValue = null },
				new AggregationData { Id = 3, GroupId = 1, DataValue = 3 },
				new AggregationData { Id = 4, GroupId = 1, DataValue = 1 },
				new AggregationData { Id = 5, GroupId = 1, DataValue = 5 },
				new AggregationData { Id = 6, GroupId = 1, DataValue = 6 },

				new AggregationData { Id = 7, GroupId = 2, DataValue = 7 },
				new AggregationData { Id = 8, GroupId = 2, DataValue = 8 },
				new AggregationData { Id = 9, GroupId = 2, DataValue = 9 },
				new AggregationData { Id = 10, GroupId = 2, DataValue = null },
				new AggregationData { Id = 11, GroupId = 2, DataValue = 11 },
				new AggregationData { Id = 12, GroupId = 2, DataValue = 7 },

				new AggregationData { Id = 13, GroupId = 3, DataValue = 13 },
				new AggregationData { Id = 14, GroupId = 3, DataValue = 16 },
				new AggregationData { Id = 15, GroupId = 3, DataValue = 16 },
				new AggregationData { Id = 16, GroupId = 3, DataValue = 16 },
				new AggregationData { Id = 17, GroupId = 3, DataValue = null },
				new AggregationData { Id = 18, GroupId = 3, DataValue = 18 },
			};
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess])]
		[Test]
		public void AggregateOnGroupReachedThroughLet([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(AggregationData.Data);

			// Two `let`s put the grouping behind nested transparent identifiers, so an aggregate written against
			// `g` itself reaches the aggregation builder as `Ref(anon).<ti1>.<ti0>.g.Count()` — `g`'s context is
			// reachable only through the projection, never as a literal sub-expression. Coverage for that shape.
			//
			// COUNT(DISTINCT x) ignores NULLs while LINQ-to-Objects counts null as a distinct value, so the nulls
			// are filtered out up front — this test is about the projection shape, not that divergence.
			var query =
				from t in table
				where t.DataValue != null
				group t by t.GroupId
				into g
				let evens    = g.Where(x => x.DataValue % 2 == 0)
				let distinct = g.Select(x => x.DataValue).Distinct()
				select new
				{
					GroupId    = g.Key,
					Direct     = g.Count(),
					FromEvens  = evens.Count(),
					FromValues = distinct.Count(),
				};

			AssertQuery(query);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void CountInGroup([DataSources] string context)
		{
			var data = AggregationData.Data;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				where t.DataValue != null
				group t by t.GroupId
				into g
				let filtered = g.Where(x => x.DataValue % 2 == 0)
				let filteredDistinct = filtered.Select(x => x.DataValue).Distinct()
				let nonfilteredDistinct = g.Select(x => x.DataValue).Distinct()
				select new
				{
					GroupId                  = g.Key,
					Simple                   = g.Count(),
					WithFilter               = g.Count(x => x.DataValue % 2 == 0),
					Projection               = g.Select(x => x.DataValue).Count(),
					Distinct                 = g.Select(x => x.DataValue).Distinct().Count(),
					DistinctWithFilter       = g.Select(x => x.DataValue).Distinct().Count(x => x % 2 == 0),
					FilterDistinct           = g.Select(x => x.DataValue).Where(x => x      % 2 == 0).Distinct().Count(),
					FilterDistinctWithFilter = g.Select(x => x.DataValue).Where(x => x      % 2 == 0).Distinct().Count(x => x % 2 == 0),

					SubFilter           = filtered.Count(),
					SubFilterDistinct   = filteredDistinct.Count(),
					SubNoFilterDistinct = nonfilteredDistinct.Count(),
				};

			AssertQuery(query);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void SumInGroup([DataSources] string context)
		{
			var data = AggregationData.Data;

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				group t by new { t.GroupId }  into g
				select new
				{
					GroupId          = g.Key,
					Simple           = g.Sum(x => x.DataValue),
					Projection       = g.Select(x => x.DataValue).Sum(),
					Filter           = g.Where(x => x.DataValue % 2 == 0).Sum(x => x.DataValue),
					FilterProjection = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Sum(),
					Distinct         = g.Select(x=> x.DataValue).Distinct().Sum(),
					FilterDistinct1   = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Sum(),
					FilterDistinct2   = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Sum(x => x),
				};

			AssertQuery(query);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void MinInGroup([DataSources] string context)
		{
			var data = AggregationData.Data;

			using var db    = GetDataContext(context, o => o.UseGuardGrouping(false));
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				group t by new { t.GroupId }  into g
				select new
				{
					GroupId          = g.Key,
					Simple           = g.Min(x => x.DataValue),
					Projection       = g.Select(x => x.DataValue).Min(),
					Filter           = g.Where(x => x.DataValue % 2 == 0).Min(x => x.DataValue),
					FilterProjection = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Min(),
					Distinct         = g.Select(x=> x.DataValue).Distinct().Min(),
					FilterDistinct1  = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Min(),
					FilterDistinct2  = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Min(x => x),
				};

			AssertQuery(query);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void MaxInGroup([DataSources] string context)
		{
			var data = AggregationData.Data;

			using var db    = GetDataContext(context, o => o.UseGuardGrouping(false));
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				group t by new { t.GroupId }  into g
				select new
				{
					GroupId          = g.Key,
					Simple           = g.Max(x => x.DataValue),
					Projection       = g.Select(x => x.DataValue).Max(),
					Filter           = g.Where(x => x.DataValue % 2 == 0).Max(x => x.DataValue),
					FilterProjection = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Max(),
					Distinct         = g.Select(x=> x.DataValue).Distinct().Max(),
					FilterDistinct1  = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Max(),
					FilterDistinct2  = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Max(x => x),
				};

			AssertQuery(query);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void AverageInGroup([DataSources] string context)
		{
			var data = AggregationData.Data;

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				where t.DataValue != null
				group t by t.GroupId into g
				select new
				{
					GroupId          = g.Key,
					Simple           = g.Average(x => x.DataValue),
					Projection       = g.Select(x => x.DataValue).Average(),
					Filter           = g.Where(x => x.DataValue % 2 == 0).Average(x => x.DataValue),
					FilterProjection = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Average(),
					Distinct         = Math.Round((decimal)g.Select(x=> x.DataValue).Distinct().Average()!, 4),
					FilterDistinct1  = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Average(),
					FilterDistinct2  = g.Where(x => x.DataValue % 2 == 0).Select(x => x.DataValue).Distinct().Average(x => x),
				};

			AssertQuery(query);
		}

		[Test]
		public void SelectMax([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select g.Max(c => c.ChildID),
				from ch in db.Child
				group ch by ch.ParentID into g
				select g.Max(c => c.ChildID)
			);
		}

		[Test]
		public void JoinMax([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				join max in
						from ch1 in Child
						group ch1 by ch1.ParentID into g
						select g.Max(c => c.ChildID)
					on ch.ChildID equals max
				select ch,
				from ch in db.Child
				join max in
						from ch1 in db.Child
						group ch1 by ch1.ParentID into g
						select g.Max(c => c.ChildID)
					on ch.ChildID equals max
				select ch
			);
		}

		[Test]
		public void Min1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Child.Min(c => c.ChildID), Is.EqualTo(Child.Min(c => c.ChildID))
			);
		}

		[Test]
		public void Min2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Child.Select(c => c.ChildID).Min(), Is.EqualTo(Child.Select(c => c.ChildID).Min())
			);
		}

		[Test]
		public void Max1([DataSources] string context)
		{
			var expected = Child.Max(c => c.ChildID);
			Assert.That(expected, Is.Not.Zero);

			using var db = GetDataContext(context);
			Assert.That(db.Child.Max(c => c.ChildID), Is.EqualTo(expected));
		}

		[Test]
		public void Max11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Child.Max(c => c.ChildID > 20), Is.EqualTo(Child.Max(c => c.ChildID > 20))
			);
		}

		[Test]
		public void Max12([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Child.Max(c => (bool?)(c.ChildID > 20)), Is.EqualTo(Child.Max(c => (bool?)(c.ChildID > 20)))
			);
		}

		[Test]
		public void Max2([DataSources] string context)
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

			Assert.That(result.Max(p => p.ParentID), Is.EqualTo(expected.Max(p => p.ParentID)));
		}

		[Test]
		public void Max3([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(
				db.Child.Select(c => c.ChildID).Max(), Is.EqualTo(Child.Select(c => c.ChildID).Max())
			);
		}

		[Test]
		public void Max4([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(
					from t1 in db.Types
					join t2 in
						from sub in db.Types
						where
							sub.ID == 1 &&
							sub.DateTimeValue <= TestData.Date
						group sub by new
						{
							sub.ID
						} into g
						select new
						{
							g.Key.ID,
							DateTimeValue = g.Max(p => p.DateTimeValue)
						}
					on new { t1.ID, t1.DateTimeValue } equals new { t2.ID, t2.DateTimeValue }
					select t1.MoneyValue,
				Is.EqualTo(
					from t1 in Types
					join t2 in
						from sub in Types
						where
							sub.ID == 1 &&
							sub.DateTimeValue <= TestData.Date
						group sub by new
						{
							sub.ID
						} into g
						select new
						{
							g.Key.ID,
							DateTimeValue = g.Max(p => p.DateTimeValue)
						}
					on new { t1.ID, t1.DateTimeValue } equals new { t2.ID, t2.DateTimeValue }
					select t1.MoneyValue
				).Within(FloatingPointDeltaPercent).Percent
			);
		}

		[Test]
		public void Average1([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(
				(int)Child.Average(c => c.ChildID), Is.EqualTo((int)db.Child.Average(c => c.ChildID))
			);
		}

		[Test]
		public void Average2([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(
				(int)db.Child.Select(c => c.ChildID).Average(), Is.EqualTo((int)Child.Select(c => c.ChildID).Average())
			);
		}

		[Test]
		public void GroupByAssociation1([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from ch in GrandChild1
				group ch by ch.Parent into g
				where g.Count() > 2
				select g.Key.Value1,

				from ch in db.GrandChild1
				group ch by ch.Parent into g
				where g.Count() > 2
				select g.Key.Value1
			);
		}

		[Test]
		public void GroupByAssociation101([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from ch in GrandChild1
				group ch by ch.Parent into g
				where g.Max(_ => _.ParentID) > 2
				select g.Key.Value1,

				from ch in db.GrandChild1
				group ch by ch.Parent into g
				where g.Max(_ => _.ParentID) > 2
				select g.Key.Value1
			);
		}

		[Test]
		public void GroupByAssociation102([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from ch in GrandChild1
				group ch by ch.Parent
				into g
				where g.Count(_ => _.ChildID >= 20) > 2
				select g.Key.Value1,

				from ch in db.GrandChild1
				group ch by ch.Parent
				into g
				where g.Count(_ => _.ChildID >= 20) > 2
				select g.Key.Value1
			);
		}

		[Test]
		public void GroupByAssociation1022([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from ch in GrandChild1
				group ch by ch.Parent into g
				where g.Count(_ => _.ChildID >= 20) > 2 && g.Where(_ => _.ChildID >= 19).Sum(p => p.ParentID) > 0
				select g.Key.Value1,

				from ch in db.GrandChild1
				group ch by ch.Parent into g
				where g.Count(_ => _.ChildID >= 20) > 2 && g.Where(_ => _.ChildID >= 19).Sum(p => p.ParentID) > 0
				select g.Key.Value1
			);
		}

		[Test]
		public void GroupByAssociation1023([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in GrandChild1
				group ch by ch.Parent into g
				where
					g.Count(_ => _.ChildID >= 20) > 2 &&
					g.Where(_ => _.ChildID >= 19).Sum(p => p.ParentID) > 0 &&
					g.Where(_ => _.ChildID >= 19).Max(p => p.ParentID) > 0
				select g.Key.Value1,

				from ch in db.GrandChild1
				group ch by ch.Parent into g
				where
					g.Count(_ => _.ChildID >= 20) > 2 &&
					g.Where(_ => _.ChildID >= 19).Sum(p => p.ParentID) > 0 &&
					g.Where(_ => _.ChildID >= 19).Max(p => p.ParentID) > 0
				select g.Key.Value1
			);
		}

		[Test]
		public void GroupByAssociation1024([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in GrandChild1
				group ch by ch.Parent into g
				where
					g.Count(_ => _.ChildID >= 20) > 2 &&
					g.Where(_ => _.ChildID >= 19).Sum(p => p.ParentID) > 0 &&
					g.Where(_ => _.ChildID >= 19).Max(p => p.ParentID) > 0 &&
					g.Where(_ => _.ChildID >= 18).Max(p => p.ParentID) > 0
				select g.Key.Value1,

				from ch in db.GrandChild1
				group ch by ch.Parent into g
				where
					g.Count(_ => _.ChildID >= 20) > 2 &&
					g.Where(_ => _.ChildID >= 19).Sum(p => p.ParentID) > 0 &&
					g.Where(_ => _.ChildID >= 19).Max(p => p.ParentID) > 0 &&
					g.Where(_ => _.ChildID >= 18).Max(p => p.ParentID) > 0
				select g.Key.Value1
			);
		}

		[Test]
		public void GroupByAssociation2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in GrandChild1
				group ch by ch.Parent into g
				where g.Count() > 2 && g.Key.ParentID != 1
				select g.Key.Value1,

				from ch in db.GrandChild1
				group ch by ch.Parent into g
				where g.Count() > 2 && g.Key.ParentID != 1
				select g.Key.Value1
			);
		}

		[Test]
		public void GroupByAssociation3([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var result =
				from p in db.Product
				group p by p.Category into g
				where g.Count() == 12
				select g.Key.CategoryName;

			var list = result.ToList();
			Assert.That(list, Has.Count.EqualTo(3));
		}

		[Test]
		public void GroupByAssociation4([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var result =
				from p in db.Product
				group p by p.Category into g
				where g.Count() == 12
				select g.Key.CategoryID;

			var list = result.ToList();
			Assert.That(list, Has.Count.EqualTo(3));
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void GroupByAggregate1([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				group p by p.Children.Count > 0 && p.Children.Average(c => c.ParentID) > 3 into g
				select g.Key,
				from p in db.Parent
				group p by p.Children.Count > 0 && p.Children.Average(c => c.ParentID) > 3 into g
				select g.Key
			);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void GroupByAggregate11([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				where p.Children.Count > 0
				group p by p.Children.Average(c => c.ParentID) > 3 into g
				select g.Key,

				from p in db.Parent
				where p.Children.Count > 0
				group p by p.Children.Average(c => c.ParentID) > 3 into g
				select g.Key
			);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void GroupByAggregate12([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				group p by p.Children.Count > 0 && p.Children.Average(c => c.ParentID) > 3 into g
				select g.Key,
				from p in db.Parent
				group p by p.Children.Count > 0 && p.Children.Average(c => c.ParentID) > 3 into g
				select g.Key
			);
		}

		[Test]
		public void GroupByAggregate2([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(new DataOptions().UseConfiguration(context).UseGuardGrouping(false));
			var dd = GetNorthwindAsList(context);
			AreEqual(
				(
					from c in dd.Customer
					group c by c.Orders.Count > 0 && c.Orders.Average(o => o.Freight) >= 80
				).ToList().Select(k => k.Key),
				(
					from c in db.Customer
					group c by c.Orders.Average(o => o.Freight) >= 80
				).ToList().Select(k => k.Key)
			);
		}

		[Test]
		public void GroupByAggregate21([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(new DataOptions().UseConfiguration(context).UseGuardGrouping(false));
			var dd = GetNorthwindAsList(context);
			// The comparison is inside the grouping key, so a tolerance on the asserted booleans cannot reach
			// it: .NET 11 converts the provider's double average to decimal exactly, so the raw average no
			// longer equals the constant. Rounding to the constant's own scale restores that on both sides.
			AreEqual(
				(
					from c in dd.Customer
					group c by c.Orders.Count > 0 && Math.Round(c.Orders.Average(o => o.Freight), 2) == 33.25m
				).ToList().Select(k => k.Key),
				(
					from c in db.Customer
					group c by Math.Round(c.Orders.Average(o => o.Freight), 2) == 33.25m
				).ToList().Select(k => k.Key)
			);
		}

		[Test]
		public void GroupByAggregate22([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(new DataOptions().UseConfiguration(context).UseGuardGrouping(false));
			var dd = GetNorthwindAsList(context);
			AreEqual(
				(
					from c in dd.Customer
					group c by c.Orders.Count > 0 && c.Orders.Average(o => o.Freight) != 33.25m
				).ToList().Select(k => k.Key),
				(
					from c in db.Customer
					group c by c.Orders.Average(o => o.Freight) != 33.25m
				).ToList().Select(k => k.Key)
			);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void GroupByAggregate3([DataSources(ProviderName.SqlCe, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				group p by p.Children.Average(c => c.ParentID) > 3
				into g
				orderby g.Key
				select g.Key;

			var expected =
				from p in Parent
				group p by p.Children.Count > 0 && p.Children.Average(c => c.ParentID) > 3
				into g
				orderby g.Key
				select g.Key;

			AreEqual(expected, query);
		}

		[Test]
		public void ByJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from c1 in Child
				join c2 in Child on c1.ChildID equals c2.ChildID + 1
				group c2 by c1.ParentID into g
				select g.Sum(_ => _.ChildID),
				from c1 in db.Child
				join c2 in db.Child on c1.ChildID equals c2.ChildID + 1
				group c2 by c1.ParentID into g
				select g.Sum(_ => _.ChildID)
			);
		}

		[Test]
		public void SelectMany([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Child.GroupBy(ch => ch.ParentID).SelectMany(g => g),
				db.Child.GroupBy(ch => ch.ParentID).SelectMany(g => g)
			);
		}

		[Test]
		public void Scalar1([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Max()),
				(from ch in db.Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Max())
			);
		}

		[Test]
		public void Scalar101([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			AreEqual(
				from ch in Child
				select ch.ChildID into id
				group id by id into g
				select g.Max(),
				from ch in db.Child
				select ch.ChildID into id
				group id by id into g
				select g.Max()
			);
		}

		[Test]
		public void Scalar2([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 group ch by ch.ParentID into g
				 select new
				 {
					 Max1 = g.Select(ch => ch.ChildID).Max(),
					 Max2 = g.Select(ch => ch.ChildID + ch.ParentID).Max()
				 }),
				(from ch in db.Child
				 group ch by ch.ParentID into g
				 select new
				 {
					 Max1 = g.Select(ch => ch.ChildID).Max(),
					 Max2 = g.Select(ch => ch.ChildID + ch.ParentID).Max()
				 })
			);
		}

		[Test]
		public void Scalar3([DataSources(ProviderName.SqlCe, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Where(id => id > 0).Max()),
				(from ch in db.Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Where(id => id > 0).Max())
			);
		}

		[Test]
		public void Scalar4([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				where g.Where(ch => ch.ParentID > 2).Select(ch => (int?)ch.ChildID).Min() != null
				select g.Where(ch => ch.ParentID > 2).Select(ch => ch.ChildID).Min(),
				from ch in db.Child
				group ch by ch.ParentID into g
				where g.Where(ch => ch.ParentID > 2).Select(ch => (int?)ch.ChildID).Min() != null
				select g.Where(ch => ch.ParentID > 2).Select(ch => ch.ChildID).Min()
			);
		}

		[Test]
		public void Scalar41([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				group ch by ch.ParentID into g
				select new { g } into g
				where g.g.Where(ch => ch.ParentID > 2).Select(ch => (int?)ch.ChildID).Min() != null
				select g.g.Where(ch => ch.ParentID > 2).Select(ch => ch.ChildID).Min(),
				from ch in db.Child
				group ch by ch.ParentID into g
				select new { g } into g
				where g.g.Where(ch => ch.ParentID > 2).Select(ch => (int?)ch.ChildID).Min() != null
				select g.g.Where(ch => ch.ParentID > 2).Select(ch => ch.ChildID).Min()
			);
		}

		[Test]
		public void Scalar5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child
				select ch.ParentID into id
				group id by id into g
				select g.Max(),
				from ch in db.Child
				select ch.ParentID into id
				group id by id into g
				select g.Max()
			);
		}

		//[Test]
		//public void Scalar51([DataSources] string context)
		//{
		//	using var db = GetDataContext(context);
		//	AreEqual(
		//		from ch in Child
		//		group ch by ch.ParentID into g
		//		select g.Max(),
		//		from ch in db.Child
		//		group ch by ch.ParentID into g
		//		select g.Max()
		//	);
		//}

		[Test]
		public void Scalar6([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 where ch.ParentID < 3
				 group ch by ch.ParentID into g
				 select g.Where(ch => ch.ParentID < 3).Max(ch => ch.ChildID))
				 ,
				(from ch in db.Child
				 where ch.ParentID < 3
				 group ch by ch.ParentID into g
				 select g.Where(ch => ch.ParentID < 3).Max(ch => ch.ChildID)));
		}

		[Test]
		public void Scalar7([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 group ch by ch.ParentID into g
				 select new { max = g.Select(ch => ch.ChildID).Max() }).Select(id => id.max)
				 ,
				(from ch in db.Child
				 group ch by ch.ParentID into g
				 select new { max = g.Select(ch => ch.ChildID).Max() }).Select(id => id.max));
		}

		[Test]
		public void Scalar8([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 group ch by ch.ParentID into g
				 select new { max = g.Max(ch => ch.ChildID) }).Select(id => id.max)
				,
				(from ch in db.Child
				 group ch by ch.ParentID into g
				 select new { max = g.Max(ch => ch.ChildID) }).Select(id => id.max));
		}

		[Test]
		public void Scalar9([DataSources(ProviderName.SqlCe, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Where(id => id < 30).Count()),
				(from ch in db.Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Where(id => id < 30).Count()));
		}

		[Test]
		public void Scalar10([DataSources(ProviderName.SqlCe, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Where(id => id < 30).Count(id => id >= 20))
				 ,
				(from ch in db.Child
				 group ch by ch.ParentID into g
				 select g.Select(ch => ch.ChildID).Where(id => id < 30).Count(id => id >= 20)));
		}

		[Test]
		public void GroupByExtraFieldBugTest([IncludeDataSources(TestProvName.AllMySql)] string context)
		{
			// https://github.com/igor-tkachev/LinqToDB/issues/42
			// extra field is generated in the GROUP BY clause, for example:
			// GROUP BY p.LastName, p.LastName <--- the second one is redundant
			// Update: GroupBy is converted to DISTINCT, so we check that only one column is present

			using var db = GetDataConnection(context);

			var q =
				from d in db.Doctor
				join p in db.Person on d.PersonID equals p.ID
				group d by p.LastName into g
				select g.Key;

			AssertQuery(q);

			var selectQuery = q.GetSelectQuery();

			selectQuery.Select.IsDistinct.ShouldBeTrue();
			selectQuery.Select.Columns.Count.ShouldBe(1);

			selectQuery.Select.Columns[0].Expression.ShouldBeOfType<SqlField>().Name.ShouldBe("LastName");
		}

		[Test]
		public void DoubleGroupBy1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in
					from p in Parent
					where p.Value1 != null
					group p by p.ParentID into g
					select new
					{
						ID = g.Key,
						Max = g.Max(t => t.Value1)
					}
				group t by t.ID into g
				select new
				{
					g.Key,
					Sum = g.Sum(t => t.Max)
				},
				from t in
					from p in db.Parent
					where p.Value1 != null
					group p by p.ParentID into g
					select new
					{
						ID = g.Key,
						Max = g.Max(t => t.Value1)
					}
				group t by t.ID into g
				select new
				{
					g.Key,
					Sum = g.Sum(t => t.Max)
				});
		}

		[Test]
		public void DoubleGroupBy2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				where p.Value1 != null
				group p by p.ParentID into g
				select new
				{
					ID = g.Key,
					Max = g.Max(t => t.Value1)
				} into t
				group t by t.ID into g
				select new
				{
					g.Key,
					Sum = g.Sum(t => t.Max)
				},
				from p in db.Parent
				where p.Value1 != null
				group p by p.ParentID into g
				select new
				{
					ID = g.Key,
					Max = g.Max(t => t.Value1)
				} into t
				group t by t.ID into g
				select new
				{
					g.Key,
					Sum = g.Sum(t => t.Max)
				});
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void InnerQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Doctor.GroupBy(s => s.PersonID).Select(s => s.Select(d => d.Taxonomy).First()),
				db.Doctor.GroupBy(s => s.PersonID).Select(s => s.Select(d => d.Taxonomy).First()));
		}

		[Test]
		public void CalcMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from parent in Parent
				from child in Person
				where child.ID == parent.ParentID
				let data = new
				{
					parent.Value1,
					Value = child.FirstName == "John" ? child.FirstName : "a"
				}
				group data by data.Value into groupedData
				select new
				{
					groupedData.Key,
					Count = groupedData.Count()
				},
				from parent in db.Parent
				from child in db.Person
				where child.ID == parent.ParentID
				let data = new
				{
					parent.Value1,
					Value = child.FirstName == "John" ? child.FirstName : "a"
				}
				group data by data.Value into groupedData
				select new
				{
					groupedData.Key,
					Count = groupedData.Count()
				});
		}

		[Test]
		public void GroupByNone([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from parent in Parent
				group parent by Sql.GroupBy.None into gr
				select new
				{
					Min = gr.Min(p => p.ParentID),
					Max = gr.Max(p => p.ParentID),
				},
				from parent in db.Parent
				group parent by Sql.GroupBy.None into gr
				select new
				{
					Min = gr.Min(p => p.ParentID),
					Max = gr.Max(p => p.ParentID),
				});
		}

		[Test]
		public void EmptySetAggregateNullability([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = from parent in db.Parent
						where parent.ParentID == -1
						group parent by Sql.GroupBy.None into gr
						select new
						{
							Min = gr.Min(p => p.ParentID),
							Max = gr.Max(p => p.ParentID),
							Avg = gr.Average(p => p.ParentID),
							Sum = gr.Sum(p => p.ParentID),
							Count = gr.Count(),
						};

			// aggregates (except count) return null on empty set
			var result = query.AsSubQuery().Where(r => r.Min != 0).Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result, Is.EqualTo(1));
				Assert.That(db.LastQuery, Contains.Substring("IS NULL"));
			}

			result = query.AsSubQuery().Where(r => r.Max != 0).Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result, Is.EqualTo(1));
				Assert.That(db.LastQuery, Contains.Substring("IS NULL"));
			}

			result = query.AsSubQuery().Where(r => r.Avg != 0).Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result, Is.EqualTo(1));
				Assert.That(db.LastQuery, Contains.Substring("IS NULL"));
			}

			result = query.AsSubQuery().Where(r => r.Sum != 0).Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result, Is.EqualTo(1));
				Assert.That(db.LastQuery, Contains.Substring("IS NULL"));
			}

			result = query.AsSubQuery().Where(r => r.Count != 0).Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result, Is.Zero);
				Assert.That(db.LastQuery, Does.Not.Contains("IS NULL"));
			}
		}

		[Test]
		public void GroupByExpression([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var defValue = 10;

			AreEqual(
				from parent in Parent
				group parent by Sql.GroupBy.None into gr
				select new
				{
					Min = Sql.AsSql(gr.Min(p => (int?)p.ParentID) ?? defValue),
				},
				from parent in db.Parent
				group parent by Sql.GroupBy.None into gr
				select new
				{
					Min = Sql.AsSql(gr.Min(p => (int?)p.ParentID) ?? defValue),
				});
		}

		[Test]
		public void GroupByDate1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in Types
				group t by new { t.DateTimeValue.Month, t.DateTimeValue.Year } into grp
				select new
				{
					Total = grp.Sum(_ => _.MoneyValue),
					year = grp.Key.Year,
					month = grp.Key.Month
				},
				from t in db.Types
				group t by new { t.DateTimeValue.Month, t.DateTimeValue.Year } into grp
				select new
				{
					Total = grp.Sum(_ => _.MoneyValue),
					year = grp.Key.Year,
					month = grp.Key.Month
				});
		}

		[Test]
		public void GroupByDate2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in Types2
				group t by new { t.DateTimeValue!.Value.Month, t.DateTimeValue.Value.Year } into grp
				select new
				{
					Total = grp.Sum(_ => _.MoneyValue),
					year = grp.Key.Year,
					month = grp.Key.Month
				},
				from t in db.Types2
				group t by new { t.DateTimeValue!.Value.Month, t.DateTimeValue.Value.Year } into grp
				select new
				{
					Total = grp.Sum(_ => _.MoneyValue),
					year = grp.Key.Year,
					month = grp.Key.Month
				});
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void GroupByDate3([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
			var query = from t in db.Types2
						group t by new { Date = Sql.MakeDateTime(t.DateTimeValue!.Value.Year, t.DateTimeValue.Value.Month, 1) } into grp
						select new
						{
							Total = grp.Sum(_ => _.MoneyValue),
							year  = grp.Key.Date!.Value.Year,
							month = grp.Key.Date.Value.Month
						};

			var result = query.ToList();

			AreEqualWithinDelta(
				from t in Types2
				group t by new { Date = Sql.MakeDateTime(t.DateTimeValue!.Value.Year, t.DateTimeValue.Value.Month, 1) } into grp
				select new
				{
					Total = grp.Sum(_ => _.MoneyValue),
					year = grp.Key.Date!.Value.Year,
					month = grp.Key.Date.Value.Month
				},
				from t in db.Types2
				group t by new { Date = Sql.MakeDateTime(t.DateTimeValue!.Value.Year, t.DateTimeValue.Value.Month, 1) } into grp
				select new
				{
					Total = grp.Sum(_ => _.MoneyValue),
					year = grp.Key.Date!.Value.Year,
					month = grp.Key.Date.Value.Month
				});
		}

		[Test]
		public void GroupByCount([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
					       (from t in db.Child group t by t.ParentID into gr select new { gr.Key, List = gr.ToList() }).Count(),
				Is.EqualTo((from t in    Child group t by t.ParentID into gr select new { gr.Key, List = gr.ToList() }).Count())
			);
		}

		[Test]
		public void AggregateAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Child
				group t by t.ParentID into grp
				select new
				{
					Value = grp.Sum(c => c.Parent!.Value1 ?? 0)
				},
				from t in db.Child
				group t by t.ParentID into grp
				select new
				{
					Value = grp.Sum(c => c.Parent!.Value1 ?? 0)
				});
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void FirstGroupBy([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			Assert.That(
					(
						from t in db.Child
						group t by t.ParentID into gr
						select gr.OrderByDescending(g => g.ChildID).First()
					).AsEnumerable().OrderBy(t => t.ChildID),
				Is.EqualTo(
					(
						from t in Child
						group t by t.ParentID into gr
						select gr.OrderByDescending(g => g.ChildID).First()
					).AsEnumerable().OrderBy(t => t.ChildID)
				)
			);
		}

		public class ChildEntity
		{
			public int ParentID;
			public int ChildID;
			public int RandValue;
		}

		[Test]
		public void GroupByCustomEntity1([DataSources] string context)
		{
			// I definitly selected it by random
			var rand = 3;
			//var rand = new Random().Next(5);
			//var rand = new Random();

			using var db = GetDataContext(context);
			AreEqual(
				from e in
					from c in Child
					select new ChildEntity
					{
						RandValue = rand//.Next(5)
						,
						ParentID = c.ParentID,
					}
				group e by new { e.ParentID, e.RandValue } into g
				select new
				{
					Count = g.Count()
				},
				from e in
					from c in db.Child
					select new ChildEntity
					{
						RandValue = rand,
						ParentID = c.ParentID,
					}
				group e by new { e.ParentID, e.RandValue } into g
				select new
				{
					Count = g.Count()
				});
		}

		static int GetID(int id)
		{
			return id;
		}

		[Test]
		public void GroupByCustomEntity2([DataSources(TestProvName.AllSybase)] string context)
		{
			// pure random
			var rand = 3;

			using var db = GetDataContext(context);
			AreEqual(
				from e in
					from c in Child
					select new ChildEntity
					{
						RandValue = GetID(rand),
						ParentID = c.ParentID,
					}
				group e by new { e.ParentID, e.RandValue } into g
				select new
				{
					Count = g.Count()
				},
				from e in
					from c in db.Child
					select new ChildEntity
					{
						RandValue = GetID(rand),
						ParentID = c.ParentID,
					}
				group e by new { e.ParentID, e.RandValue } into g
				select new
				{
					Count = g.Count()
				});
		}

		[Test]
		public void JoinGroupBy1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from c in Child
				from g in c.GrandChildren
				group c by g.ParentID into gc
				select gc.Key,
				from c in db.Child
				from g in c.GrandChildren
				group c by g.ParentID into gc
				select gc.Key
			);
		}

		[Test]
		public void JoinGroupBy2([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from c in Child
				from g in c.Parent!.Children
				group g by g.ParentID into gc
				select gc.Key,
				from c in db.Child
				from g in c.Parent!.Children
				group g by g.ParentID into gc
				select gc.Key
			);
		}

		[Test]
		public void OrderByGroupBy([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query1 =
				from c in db.Child
				orderby c.ChildID, c.ParentID
				select c;

			var query2 =
				from c1 in query1
				group c1 by c1.ParentID into c2
				select c2.Key;

			query2.ToArray();

			var orderItems = query2.GetSelectQuery().OrderBy.Items;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(orderItems, Has.Count.EqualTo(1));
				Assert.That(QueryHelper.GetUnderlyingField(orderItems[0].Expression)!.Name, Is.EqualTo("ParentID"));
			}
		}

		[Test]
		public void CountGroupBy1([DataSources()] string context)
		{
			using var db = GetDataContext(context);
			var query =
				from c in db.Child
				orderby c.ChildID
				select c;

			query.Count();
		}

		[Test]
		public void CountGroupBy2([DataSources()] string context)
		{
			using var db = GetDataContext(context);
			var query =
				from c in db.Child.OrderBy(c => c.ChildID)
				join p in db.Parent on c.ParentID equals p.ParentID
				select new { c, p };

			query.Count();
		}

		[Test]
		public void CountGroupBy3([DataSources()] string context)
		{
			using var db = GetDataContext(context);
			var query = from p in db.Parent
						join c in db.Child.OrderBy(c => c.ChildID) on p.ParentID equals c.ParentID
						select new { c, p };

			query.Count();
		}

		void CheckGuardedQuery<TKey, TEntity>(IQueryable<IGrouping<TKey, TEntity>> grouping)
			where TKey : notnull
		{
			Assert.That(() =>
			{
				grouping.ToDictionary(_ => _.Key, _ => _.ToList());
			}, Throws.TypeOf<LinqToDBException>());

			grouping.DisableGuard().ToDictionary(_ => _.Key, _ => _.ToList());
		}

		[Test]
		public void GroupByGuard([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(true));
			// group on client
			var dictionary1 = db.Person
					.AsEnumerable()
					.GroupBy(_ => _.Gender)
					.ToDictionary(_ => _.Key, _ => _.ToList());

			var dictionary2 = Person
					.AsEnumerable()
					.GroupBy(_ => _.Gender)
					.ToDictionary(_ => _.Key, _ => _.ToList());

			Assert.That(dictionary1, Has.Count.EqualTo(dictionary2.Count));
			Assert.That(dictionary1.First().Value, Has.Count.EqualTo(dictionary2.First().Value.Count));

			var __ =
				(
					from p in db.Person
					group p by p.Gender into gr
					select new { gr.Key, Count = gr.Count() }
				)
				.ToDictionary(_ => _.Key);

			CheckGuardedQuery(db.Person.GroupBy(_ => _.Gender));
			CheckGuardedQuery(db.Person.GroupBy(_ => _));

			Assert.That(() =>
			{
				db.Person
					.GroupBy(_ => _)
					.ToList();
			}, Throws.TypeOf<LinqToDBException>());

			db.Person
				.GroupBy(_ => _)
				.DisableGuard()
				.ToList();
		}

		[Test]
		public void GroupByGuardCheckOptions([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool guard)
		{
			using var db = GetDataContext(context, b => b.UseGuardGrouping(guard));
			// group on client
			var query = db.Person
					.GroupBy(_ => _.Gender);

			var act = () => query.ToList();
			if (guard)
				act.ShouldThrow<LinqToDBException>();
			else
				act();
		}

		[Sql.Expression("{0}", ServerSideOnly = true)]
		private static int Noop(int value)
		{
			throw new ServerSideOnlyException(nameof(Noop));
		}

		[Test]
		public void GroupByExpression2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Child
				.GroupBy(_ => Noop(_.ChildID))
				.Select(_ => new
				{
					x = _.Key,
					y = _.Average(r => r.ParentID)
				})
				.ToList();
		}

		[Table("Stone")]
		public class Stone
		{
			[PrimaryKey, Identity] public int     Id           { get; set; } // int
			[Column, NotNull     ] public string  Name         { get; set; } = null!; // nvarchar(256)
			[Column, Nullable    ] public bool?   Enabled      { get; set; } // bit
			[Column, Nullable    ] public string? ImageFullUrl { get; set; } // nvarchar(255)
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/672")]
		// Sybase is not listed: DataSources excludes it below, so it never runs this test.
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupByNameSelectFirstWithGuardDisabled([DataSources(TestProvName.AllSybase)] string context)
		{
			using (var db = GetDataContext(context, o => o.UseGuardGrouping(false)))
			using (db.CreateLocalTable<Stone>())
			{
				db.Insert(new Stone() { Id = 1, Name = "group1", Enabled = true, ImageFullUrl = "123" });
				db.Insert(new Stone() { Id = 2, Name = "group1", Enabled = true, ImageFullUrl = "123" });
				db.Insert(new Stone() { Id = 3, Name = "group2", Enabled = true, ImageFullUrl = "123" });

				IQueryable<Stone> stones;
				stones = from s in db.GetTable<Stone>() where s.Enabled == true select s;

				stones = from s in stones
						 where !s.Name.StartsWith("level - ") && s.ImageFullUrl!.Length > 0
						 group s by s.Name
							  into sG
						 select sG.First();

				var list = stones.ToList();
			}
		}

		[Table]
		sealed class GroupByTimeStampTable
		{
			[PrimaryKey] public int Id;
			[Column] public DateTime TimeStamp;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/680")]
		public void GroupByCountWithPredicateSingleSelect([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable<GroupByTimeStampTable>();
			var result = (from record in table
						  group record by record.TimeStamp into g
						  select new
						  {
							  res = g.Count(r => r.TimeStamp > TestData.DateTime),
						  }).ToList();

			var index = db.LastQuery!.IndexOf("SELECT");
			Assert.That(index, Is.Not.EqualTo(-1));
			index = db.LastQuery.IndexOf("SELECT", index + 1);
			Assert.That(index, Is.EqualTo(-1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/434")]
		public void GroupJoinToListFilterByCapturedString([DataSources] string context)
		{
			var input = "test";

			using var db = GetDataContext(context);
			var result = db.Person.GroupJoin(db.Patient, re => re.ID, ri => ri.PersonID, (re, ri) => new
			{
				Name = re.FirstName,
				Roles = ri.ToList().Select(p => p.Diagnosis)
			}).Where(p => p.Name.ToLower().Contains(input.ToLower())).ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/434")]
		public void GroupJoinToListFilterByConstantString([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.Person.GroupJoin(db.Patient, re => re.ID, ri => ri.PersonID, (re, ri) => new
			{
				Name = re.FirstName,
				Roles = ri.ToList().Select(p => p.Diagnosis)
			}).Where(p => p.Name.ToLower().Contains("test".ToLower())).ToList();
		}

		[Table(Name = "GroupByInstrument")]
		public class Instrument
		{
			[Column, PrimaryKey, NotNull] public int InstrumentID { get; set; } // int
			[Column(Length = 1), Nullable] public TradingStatus? TradingStatus { get; set; } // char(1)

			public static readonly Instrument[] Data = new[]
			{
				new Instrument() { InstrumentID = 1 },
				new Instrument() { InstrumentID = 2, TradingStatus = GroupByTests.TradingStatus.Active },
				new Instrument() { InstrumentID = 3, TradingStatus = GroupByTests.TradingStatus.Delisted }
			};
		}

		public enum TradingStatus
		{
			[MapValue("A")] Active,
			[MapValue("D")] Delisted,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/913")]
		public void GroupByEnumComparisonKey([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Instrument.Data);
			var q =
				from i in table
				group i by new
				{
					IsDelisted = i.TradingStatus == TradingStatus.Delisted
				}
				into g
				select new
				{
					g.Key.IsDelisted,
					Count = g.Count(),
				};

			var x = q.ToList().OrderBy(_ => _.Count).ToArray();

			Assert.That(x, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(x[0].IsDelisted, Is.True);
				Assert.That(x[0].Count, Is.EqualTo(1));
				Assert.That(x[1].IsDelisted, Is.False);
				Assert.That(x[1].Count, Is.EqualTo(2));
			}
		}

		sealed class GroupByActiveFlagTable
		{
			[PrimaryKey]
			public int UserID { get; set; }
			[Column]
			public int SiteID { get; set; }
			[Column]
			public bool Active { get; set; }

			public static readonly GroupByActiveFlagTable[] TestData = new []
			{
				new GroupByActiveFlagTable() { UserID = 1, SiteID = 1, Active = true  },
				new GroupByActiveFlagTable() { UserID = 2, SiteID = 1, Active = false },
				new GroupByActiveFlagTable() { UserID = 3, SiteID = 1, Active = true  },
				new GroupByActiveFlagTable() { UserID = 4, SiteID = 2, Active = false },
				new GroupByActiveFlagTable() { UserID = 5, SiteID = 2, Active = true  },
				new GroupByActiveFlagTable() { UserID = 6, SiteID = 2, Active = false },
				new GroupByActiveFlagTable() { UserID = 7, SiteID = 2, Active = false },
				new GroupByActiveFlagTable() { UserID = 8, SiteID = 3, Active = false },
				new GroupByActiveFlagTable() { UserID = 9, SiteID = 4, Active = true  },
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1078")]
		public void GroupByConditionalValueCount([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupByActiveFlagTable.TestData);
			var query =
				from u in table
				group u.Active ? 1 : 0 by u.SiteID into grp
				select new
				{
					SiteID   = grp.Key,
					Total    = grp.Count(),
					Inactive = grp.Count(_ => _ == 0)
				};

			var res = query.ToList().OrderBy(_ => _.SiteID).ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].SiteID, Is.EqualTo(1));
				Assert.That(res[0].Total, Is.EqualTo(3));
				Assert.That(res[0].Inactive, Is.EqualTo(1));

				Assert.That(res[1].SiteID, Is.EqualTo(2));
				Assert.That(res[1].Total, Is.EqualTo(4));
				Assert.That(res[1].Inactive, Is.EqualTo(3));

				Assert.That(res[2].SiteID, Is.EqualTo(3));
				Assert.That(res[2].Total, Is.EqualTo(1));
				Assert.That(res[2].Inactive, Is.EqualTo(1));

				Assert.That(res[3].SiteID, Is.EqualTo(4));
				Assert.That(res[3].Total, Is.EqualTo(1));
				Assert.That(res[3].Inactive, Is.Zero);
			}
		}

		sealed class GroupByConstantKeyTable
		{
			[PrimaryKey] public int IdId { get; internal set; }
			public int MyOtherId { get; internal set; }
			public int Status { get; internal set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1198")]
		public void GroupByConstantKeyCountWithPredicate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<GroupByConstantKeyTable>();
			var stats = (from t in table
						 where t.MyOtherId == 12
						 group t by 1 into g
						 select new
						 {
							 MyGroupedCount = g.Count(i => i.Status == 3),
						 }).FirstOrDefault();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2306")]
		public void GuardGroupingOffOnThenDisableGuard([DataSources] string context)
		{
			using (var db = GetDataContext(context, o => o.UseGuardGrouping(false).UseDisableQueryCache(true)))
			{
				db.Person.GroupBy(p => p.ID).ToDictionary(g => g.Key, g => g.Select(p => p.LastName).ToList());
			}

			using (var db = GetDataContext(context, o => o.UseGuardGrouping(true).UseDisableQueryCache(true)))
			{
				Assert.That(() => db.Person.GroupBy(p => p.ID).ToDictionary(g => g.Key, g => g.Select(p => p.LastName).ToList()), Throws.TypeOf<LinqToDBException>());
			}

			using (var db = GetDataContext(context, o => o.UseGuardGrouping(true).UseDisableQueryCache(true)))
			{
				db.Person.GroupBy(p => p.ID).DisableGuard().ToDictionary(g => g.Key, g => g.Select(p => p.LastName).ToList());
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2306")]
		public void GuardGroupingOnThenOffThenDisableGuard([DataSources] string context)
		{
			using (var db = GetDataContext(context, o => o.UseGuardGrouping(true).UseDisableQueryCache(true)))
			{
				Assert.That(() => db.Person.GroupBy(p => p.ID).ToDictionary(g => g.Key, g => g.Select(p => p.LastName).ToList()), Throws.TypeOf<LinqToDBException>());
			}

			using (var db = GetDataContext(context, o => o.UseGuardGrouping(false).UseDisableQueryCache(true)))
			{
				db.Person.GroupBy(p => p.ID).ToDictionary(g => g.Key, g => g.Select(p => p.LastName).ToList());
			}

			using (var db = GetDataContext(context, o => o.UseGuardGrouping(true).UseDisableQueryCache(true)))
			{
				db.Person.GroupBy(p => p.ID).DisableGuard().ToDictionary(g => g.Key, g => g.Select(p => p.LastName).ToList());
			}
		}

		[Test]
		public void GroupByConcatenatedConstants([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query = db.Person
				.Select(_ => 1)
				.Concat(db.Person.Select(_ => 2))
				.GroupBy(_ => _)
				.Select(_ => new { _.Key, Count = _.Count() })
				.Where(_ => _.Key == 1)
				.Select(_ => _.Count)
				.Where(_ => _ > 1)
				.Count();
		}

		[Test]
		public void GroupByWithSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var emptyEquery = db.Person
				.Select(_ => 1)
				.Where(_ => false);

			var query = emptyEquery
				.GroupBy(_ => _)
				.Select(_ => new { _.Key, Count = _.Count() })
				.ToList();

			Assert.That(query, Is.Empty);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3668")]
		public void GroupByWithPositionalParametersOfDifferentTypes([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var id   = 1;
			var name = "test";

			// use two parameters with different types to ensure fix works with positional parameters
			var result = db.Person
				.Where(x => (x.ID == id && x.LastName != name) || (x.FirstName != name && x.ID - 1 == id))
				.GroupBy(x => x.ID, x => x).DisableGuard()
				.ToList();

			foreach (var x in result)
			{
				foreach (var y in x)
				{
				}
			}
		}

		[Table]
		public class GroupByYearMonthPartsTable
		{
			[Column, NotNull, PrimaryKey] public int?      LETO     { get; set; }
			[Column, NotNull, PrimaryKey] public int?      STEVILKA { get; set; }
			[Column                     ] public DateTime? DATUM    { get; set; }
			[Column                     ] public decimal?  SKUPAJ   { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3761")]
		// PostgreSQL 9.4+ (make_timestamp)
		public void GroupByYearMonthParts([DataSources(TestProvName.AllYdb, TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSqlServer2005, TestProvName.AllSybase, TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<GroupByYearMonthPartsTable>();

			var query = table.Where(n => n.DATUM < new DateTime(2019, 1, 1))
				.GroupBy(
					n => new
					{
						n.DATUM.GetValueOrDefault().Year,
						n.DATUM.GetValueOrDefault().Month
					},
					(k, n) => new
					{
						k.Year,
						k.Month,
						Sum = n.Sum(nal => nal.SKUPAJ)
					});

			query.ToList();
			Assert.That(query.GetSelectQuery().GroupBy.Items, Has.Count.EqualTo(2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3761")]
		// PostgreSQL 9.4+ (make_timestamp); GROUPING SETS 9.5+
		public void GroupByYearMonthPartsInUnionAll([DataSources(TestProvName.AllYdb, TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSqlServer2005, TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<GroupByYearMonthPartsTable>();

			var query = table.Where(n => n.DATUM < new DateTime(2019, 1, 1))
				.GroupBy(
					n => new
					{
						n.DATUM.GetValueOrDefault().Year,
						n.DATUM.GetValueOrDefault().Month
					},
					(k, n) => new
					{
						k.Year,
						k.Month,
						Sum = n.Sum(nal => nal.SKUPAJ)
					})
				.UnionAll(
					table
						.Where(n => n.DATUM >= new DateTime(2019, 1, 1))
						.GroupBy(
							n => new
							{
								n.DATUM.GetValueOrDefault().Year,
								n.DATUM.GetValueOrDefault().Month
							},
							(k, n) => new
							{
								k.Year,
								k.Month,
								Sum = n.Sum(nal => nal.SKUPAJ)
							}));

			query.ToList();

			var sql = query.GetSelectQuery();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(sql.GroupBy.Items, Has.Count.EqualTo(2));
				Assert.That(sql.SetOperators[0].SelectQuery.GroupBy.Items, Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3872")]
		public void GroupByMaxConcatWithPlainSelect([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<GroupByYearMonthPartsTable>();

			var query1 = db.Person.GroupBy(_ => 1).Select(r => r.Max(r => r.ID));

			var query2 = db.Person.Select(r => r.ID);
			var query  = query1.Concat(query2);

			query.ToList();

			var ast = query.GetSelectQuery();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ast.GroupBy.Items, Is.Empty);
				Assert.That(ast.From.Tables, Has.Count.EqualTo(1));
			}

			if (ast.From.Tables[0] is not SqlTableSource source)
			{
				Assert.Fail("fail");
			}
			else
			{
				Assert.That(source.Source.ElementType, Is.EqualTo(QueryElementType.SqlTable));
			}
		}

		sealed class Transaction
		{
			[PrimaryKey]				public int     Id         { get; set; }
										public string? InvestorId   { get; set; }
			[Column(CanBeNull = false)] public string SecurityClass { get; set; } = null!;
									public int     Units        { get; set; }

			public static readonly Transaction[] Data = new []
			{
				new Transaction() { Id = 1, InvestorId = "inv1", SecurityClass = "test", Units = 100 },
				new Transaction() { Id = 2, InvestorId = "inv1", SecurityClass = "test", Units = 200 },
				new Transaction() { Id = 3, InvestorId = "inv2", SecurityClass = "test", Units = 300 },
				new Transaction() { Id = 4, InvestorId = "inv2", SecurityClass = "test", Units = 400 },
			};
		}

		[Table(IsColumnAttributeRequired = false)]
		sealed class InvestorPayment
		{
			[PrimaryKey]				public int     Id         { get; set; }
			[Column(CanBeNull = false)] public string  InvestorId { get; set; } = null!;
										public int     NetPayment { get; set; }

			public static readonly InvestorPayment[] Data = new []
			{
				new InvestorPayment() { Id = 1, InvestorId = "inv1", NetPayment = 100 },
				new InvestorPayment() { Id = 2, InvestorId = "inv2", NetPayment = 200 },
			};
		}

		sealed class PaymentEvent
		{
			[PrimaryKey]				public int     Id           { get; set; }
										public string? Description  { get; set; }
			[Column(CanBeNull = false)] public string SecurityClass { get; set; } = null!;

			public static readonly PaymentEvent[] Data = new []
			{
				new PaymentEvent() { Id = 1, Description = "one", SecurityClass = "test" },
				new PaymentEvent() { Id = 2, Description = "two", SecurityClass = "test" },
			};
		}

		sealed class InvestorPaymentDetail
		{
			public string? InvestorId    { get; set; }
			[PrimaryKey] public int     CalculationId { get; set; }

			public static readonly InvestorPaymentDetail[] Data = new []
			{
				new InvestorPaymentDetail() { InvestorId = "inv1", CalculationId = 1 },
				new InvestorPaymentDetail() { InvestorId = "inv2", CalculationId = 2 },
			};
		}

		sealed class PaymentCalculation
		{
			[PrimaryKey] public int Id      { get; set; }
			public int EventId { get; set; }

			public static readonly PaymentCalculation[] Data = new []
			{
				new PaymentCalculation() { Id = 1, EventId = 1 },
				new PaymentCalculation() { Id = 2, EventId = 2 },
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4098")]
		public void GroupedSubqueryJoinedWithCte([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			using var transactions           = db.CreateLocalTable(Transaction.Data);
			using var investorPayments       = db.CreateLocalTable(InvestorPayment.Data);
			using var paymentEvents          = db.CreateLocalTable(PaymentEvent.Data);
			using var investorPaymentDetails = db.CreateLocalTable(InvestorPaymentDetail.Data);
			using var paymentCalculations    = db.CreateLocalTable(PaymentCalculation.Data);

			var balances = (from x in transactions
							group x by new { x.SecurityClass, x.InvestorId } into g
							select new
							{
								g.Key.InvestorId,
								g.Key.SecurityClass,
								Units = g.Sum(x => x.Units)
							});

			balances = balances.AsCte();

			var payments = (from pe in paymentEvents
							join ip in investorPayments on pe.Id equals ip.Id
							join ipd in investorPaymentDetails on ip.InvestorId equals ipd.InvestorId
							join pc in paymentCalculations on new { calc = ipd.CalculationId, eid = pe.Id } equals new { calc = pc.Id, eid = pc.EventId }
							join b in balances on new { inv = ip.InvestorId, cls = pe.SecurityClass } equals new { inv = b.InvestorId, cls = b.SecurityClass }
							select new
							{
								ip.InvestorId,
								pe.Description,
								ip.NetPayment,
								TotalUnits = b.Units
							});

			var grouppedPayments = (from x in payments
									group x by new { x.InvestorId, x.TotalUnits } into g
									select new
									{
										g.Key.InvestorId,
										TotalAmount = g.Sum(x => x.NetPayment),
										TotalUnits  = g.Key.TotalUnits
									});

			var retval = (from p in grouppedPayments
						  select new
						  {
							  INVESTORID    = p.InvestorId,
							  TOTALUNITS    = p.TotalUnits,
							  PAYMENTAMOUNT = p.TotalAmount,
						  }).ToList().OrderBy(r => r.INVESTORID).ToArray();

			Assert.That(retval, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(retval[0].INVESTORID, Is.EqualTo("inv1"));
				Assert.That(retval[0].PAYMENTAMOUNT, Is.EqualTo(100));
				Assert.That(retval[0].TOTALUNITS, Is.EqualTo(300));
				Assert.That(retval[1].INVESTORID, Is.EqualTo("inv2"));
				Assert.That(retval[1].PAYMENTAMOUNT, Is.EqualTo(200));
				Assert.That(retval[1].TOTALUNITS, Is.EqualTo(700));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4098")]
		public void GroupedSubqueryJoinedMultiKey([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			using var transactions           = db.CreateLocalTable(Transaction.Data);
			using var investorPayments       = db.CreateLocalTable(InvestorPayment.Data);
			using var paymentEvents          = db.CreateLocalTable(PaymentEvent.Data);
			using var investorPaymentDetails = db.CreateLocalTable(InvestorPaymentDetail.Data);
			using var paymentCalculations    = db.CreateLocalTable(PaymentCalculation.Data);

			var balances = (from x in transactions
							group x by new { x.SecurityClass, x.InvestorId } into g
							select new
							{
								g.Key.InvestorId,
								g.Key.SecurityClass,
								Units = g.Sum(x => x.Units)
							});

			var payments = (from pe in paymentEvents
							join ip in investorPayments on pe.Id equals ip.Id
							join ipd in investorPaymentDetails on ip.InvestorId equals ipd.InvestorId
							join pc in paymentCalculations on new { calc = ipd.CalculationId, eid = pe.Id } equals new { calc = pc.Id, eid = pc.EventId }
							join b in balances on new { inv = ip.InvestorId, cls = pe.SecurityClass } equals new { inv = b.InvestorId, cls = b.SecurityClass }
							select new
							{
								ip.InvestorId,
								pe.Description,
								ip.NetPayment,
								TotalUnits = b.Units
							});

			var grouppedPayments = (from x in payments
									group x by new { x.InvestorId, x.TotalUnits } into g
									select new
									{
										g.Key.InvestorId,
										TotalAmount = g.Sum(x => x.NetPayment),
										TotalUnits  = g.Key.TotalUnits
									});

			var retval = (from p in grouppedPayments
						  select new
						  {
							  INVESTORID    = p.InvestorId,
							  TOTALUNITS    = p.TotalUnits,
							  PAYMENTAMOUNT = p.TotalAmount,
						  }).ToList().OrderBy(r => r.INVESTORID).ToArray();

			Assert.That(retval, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(retval[0].INVESTORID, Is.EqualTo("inv1"));
				Assert.That(retval[0].PAYMENTAMOUNT, Is.EqualTo(100));
				Assert.That(retval[0].TOTALUNITS, Is.EqualTo(300));
				Assert.That(retval[1].INVESTORID, Is.EqualTo("inv2"));
				Assert.That(retval[1].PAYMENTAMOUNT, Is.EqualTo(200));
				Assert.That(retval[1].TOTALUNITS, Is.EqualTo(700));
			}
		}

		[Test]
		public void GroupSubqueryTest1([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				from pmp in
				(
					from pmp in db.Child
					group pmp by pmp.ParentID into g
					select g.Key
				)
				from pmp1 in db.Child
				select new { pmp1.ChildID });
		}

		[Test]
		public void GroupSubqueryTest2([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				from pmp1 in db.Child
				from pmp in
				(
					from pmp in db.Child
					group pmp by pmp.ParentID into g
					select g.Key
				)
				select new { pmp1.ChildID });
		}

		[Test]
		public void GroupSubqueryTest3([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				from pmp in
				(
					from pmp in db.Child
					group pmp by pmp.ParentID into g
					select g.Key
				)
				select new { pmp });
		}

		[Test]
		public void GroupByConstants([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var constants =
				from c in db.Child
				select new { ChildId = 1, ParentId = 2 };

			var query =
				from c in constants
				group c by new { c.ChildId, c.ParentId }
				into g
				select new { g.Key, Count = g.Count() };

			AssertQuery(query);
		}

		[Test]
		public void GroupByConstantsEmpty([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var constants =
				from c in db.Child.Where(c => false)
				select new { ChildId = 1, ParentId = 2 };

			var query =
				from c in constants
				group c by new { c.ChildId, c.ParentId }
				into g
				select new { g.Key, Count = g.Count() };

			AssertQuery(query);
		}

		[Test]
		public void GroupByInOuterApply([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				let cItems = p.Children.GroupBy(c => c.ParentID, (key, grouped) => new { Id = key, Count = grouped.Count() })
				select new
				{
					p.ParentID,
					First = cItems.OrderBy(x => x.Count).ThenBy(x => x.Id).FirstOrDefault()
				};

			query.ToArray();

			var selectQuery = query.GetSelectQuery();

			// We check that grouping is left in the subquery

			var sqlJoinedTable = selectQuery.From.Tables[0].Joins[0];
			sqlJoinedTable.JoinType.ShouldBe(JoinType.OuterApply);
			var joinQuery = (SelectQuery)sqlJoinedTable.Table.Source;
			joinQuery.GroupBy.IsEmpty.ShouldBeTrue();
			joinQuery.OrderBy.Items.Count.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4256")]
		public void GroupByAnonymousTypeBooleanConversion([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Types
					.Select(it => new
					{
						IsActive = true,
						Other = Convert.ToBoolean(it.SmallIntValue)
					})
					.GroupBy(it => it)
					.Select(it => it.Key));
		}

		class GroupByTypeTestClass
		{
			public required bool IsActive { get; set; }
			public required bool Other    { get; set; }

			// needed for client-side group-by by AssertQuery
			public override bool Equals(object? obj) => obj is GroupByTypeTestClass other && IsActive == other.IsActive && Other == other.Other;
			public override int GetHashCode() => IsActive.GetHashCode() ^ Other.GetHashCode();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4256")]
		public void GroupByClassBooleanConversion([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Types
					.Select(it => new GroupByTypeTestClass()
					{
						IsActive = true,
						Other = Convert.ToBoolean(it.SmallIntValue)
					})
					.GroupBy(it => it)
					.Select(it => it.Key));
		}

		class GroupByTypeTestClassNullable
		{
			public required bool? IsActive { get; set; }
			public required bool  Other    { get; set; }

			// needed for client-side group-by by AssertQuery
			public override bool Equals(object? obj) => obj is GroupByTypeTestClassNullable other && IsActive == other.IsActive && Other == other.Other;
			public override int GetHashCode() => (IsActive?.GetHashCode() ?? 0) ^ Other.GetHashCode();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4256")]
		public void GroupByClassNullableFlagBooleanConversion([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Types
					.Select(it => new GroupByTypeTestClassNullable()
					{
						IsActive = true,
						Other = Convert.ToBoolean(it.SmallIntValue)
					})
					.GroupBy(it => it)
					.Select(it => it.Key));
		}

		[Test]
		public void NoGuardException([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from outer in db.Types
				join innerGroup in
					(
						from r in db.Types
						group r by r.GuidValue into g
						select new
						{
							Id    = g.Key,
							Count = g.Count(d => d.BoolValue)
						}
					)
					on outer.GuidValue equals innerGroup.Id into rightGroup
				from inner in rightGroup.DefaultIfEmpty()
				select new
				{
					Result = (int?)inner.Count ?? 0
				};

			AssertQuery(query);
		}

		[Sql.Expression("(COUNT_BIG(*) * 100E0 / SUM(COUNT_BIG(*)) OVER())", ServerSideOnly = true, IsAggregate = true)]
		private static double CountPercentsAggregate()
		{
			throw new ServerSideOnlyException(nameof(CountPercentsAggregate));
		}

		[Sql.Expression("(COUNT_BIG(*) * 100E0 / SUM(COUNT_BIG(*)) OVER())", ServerSideOnly = true, IsWindowFunction = true)]
		private static double CountPercentsWindow()
		{
			throw new ServerSideOnlyException(nameof(CountPercentsWindow));
		}

		[Sql.Expression("(COUNT_BIG(*) * 100E0 / SUM(COUNT_BIG(*)) OVER())", ServerSideOnly = true)]
		private static double CountPercentsNoAggregate()
		{
			throw new ServerSideOnlyException(nameof(CountPercentsNoAggregate));
		}

		[Test]
		public void CustomAggregate_Having_AsAggregate([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var groupId = 2;

			var query = db.Child
				.GroupBy(c => new
				{
					id = new { c.ChildID },
					group = c.Parent!.ParentID,
				})
				.Having(g => g.Key.group == groupId)
				.Select(g => new
				{
					id = g.Key.id.ChildID,
					reference = (int?)g.Key.group,
					cnt = new
					{
						count = g.LongCount(),
						percents = CountPercentsAggregate()
					}
				})
				.OrderByDescending(_ => _.cnt.count);

			query.ToList().Count().ShouldBe(2);
		}

		[Test]
		public void CustomAggregate_Having_AsWindow([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var groupId = 2;

			var query = db.Child
				.GroupBy(c => new
				{
					id = new { c.ChildID },
					group = c.Parent!.ParentID,
				})
				.Having(g => g.Key.group == groupId)
				.Select(g => new
				{
					id = g.Key.id.ChildID,
					reference = (int?)g.Key.group,
					cnt = new
					{
						count = g.LongCount(),
						percents = CountPercentsWindow()
					}
				})
				.OrderByDescending(_ => _.cnt.count);

			query.ToList().Count().ShouldBe(2);
		}

		[Test]
		public void CustomAggregate_Having_AsExpression([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var groupId = 2;

			var query = db.Child
				.GroupBy(c => new
				{
					id = new { c.ChildID },
					group = c.Parent!.ParentID,
				})
				.Having(g => g.Key.group == groupId)
				.Select(g => new
				{
					id = g.Key.id.ChildID,
					reference = (int?)g.Key.group,
					cnt = new
					{
						count = g.LongCount(),
						percents = CountPercentsNoAggregate()
					}
				})
				.OrderByDescending(_ => _.cnt.count);

			query.ToList().Count().ShouldBe(2);
		}

		[Test]
		public void CustomAggregate_Where_AsAggregate([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var groupId = 2;

			var query = db.Child
				.GroupBy(c => new
				{
					id = new { c.ChildID },
					group = c.Parent!.ParentID,
				})
				.Where(g => g.Key.group == groupId)
				.Select(g => new
				{
					id = g.Key.id.ChildID,
					reference = (int?)g.Key.group,
					cnt = new
					{
						count = g.LongCount(),
						percents = CountPercentsAggregate()
					}
				})
				.OrderByDescending(_ => _.cnt.count);

			query.ToList().Count().ShouldBe(2);
		}

		[Test]
		public void CustomAggregate_Where_AsWindow([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var groupId = 2;

			var query = db.Child
				.GroupBy(c => new
				{
					id = new { c.ChildID },
					group = c.Parent!.ParentID,
				})
				.Where(g => g.Key.group == groupId)
				.Select(g => new
				{
					id = g.Key.id.ChildID,
					reference = (int?)g.Key.group,
					cnt = new
					{
						count = g.LongCount(),
						percents = CountPercentsWindow()
					}
				})
				.OrderByDescending(_ => _.cnt.count);

			query.ToList().Count().ShouldBe(2);
		}

		[Test]
		public void CustomAggregate_Where_AsExpression([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var groupId = 2;

			var query = db.Child
				.GroupBy(c => new
				{
					id = new { c.ChildID },
					group = c.Parent!.ParentID,
				})
				.Where(g => g.Key.group == groupId)
				.Select(g => new
				{
					id = g.Key.id.ChildID,
					reference = (int?)g.Key.group,
					cnt = new
					{
						count = g.LongCount(),
						percents = CountPercentsNoAggregate()
					}
				})
				.OrderByDescending(_ => _.cnt.count);

			query.ToList().Count().ShouldBe(2);
		}

		[Test]
		public void NestedGroupByHavingOnOuterKeyWithToList([IncludeDataSources(true, TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<TestAggregateTable>();

			var id  = TestData.Guid1;
			var id2 = TestData.Guid2;

			var now = TestData.DateTimeOffsetUtc;
			var tz  = "UTC";

			db.Insert(new TestAggregateTable()
			{
				Id          = id,
				ReferenceId = null,
				DateTime    = now
			});

			db.Insert(new TestAggregateTable()
			{
				Id          = id2,
				ReferenceId = id,
				DateTime    = now
			});

			var results = db
				.GetTable<TestAggregateTable>()
				.GroupBy(_ => new
				{
					key   = (Guid?)_.Reference!.Id,
					sort  = _.ReferenceId,
				})
				.Select(_ => _.Key)
				.OrderBy(_ => _.sort)
				.ToList()
				.Select(group => new
				{
					data = db.GetTable<TestAggregateTable>()
						.GroupBy(_ => new
						{
							id    = new { _.Id },
							group = _.Reference!.Id,
							key   = new
							{
								hours   = ByHour(_.DateTime, tz),
								minutes = ByMinute(_.DateTime, tz)
							}
						})
						.Having(_ => _.Key.group == group.key)
						.Select(_ => new
						{
							id        = _.Key.id.Id,
							reference = (Guid?)_.Key.group,
							cnt = new
							{
								count    = _.LongCount(),
								percents = CountPercents()
							},
							x = _.Key.key
						})
						.OrderByDescending(_ => _.cnt.count)
						.ToList()
				}).ToList();

			Assert.That(results, Has.Count.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].data, Has.Count.EqualTo(1));
				Assert.That(results[1].data, Has.Count.EqualTo(1));
				Assert.That(results[0].data[0].id, Is.EqualTo(id));
				Assert.That(results[0].data[0].reference, Is.Null);
				Assert.That(results[0].data[0].cnt.count, Is.EqualTo(1));
				Assert.That(results[0].data[0].cnt.percents, Is.EqualTo(100));
				Assert.That(results[0].data[0].x.hours, Is.EqualTo(now.Hour));
				Assert.That(results[0].data[0].x.minutes, Is.EqualTo(now.Minute));

				Assert.That(results[1].data[0].id, Is.EqualTo(id2));
				Assert.That(results[1].data[0].reference, Is.EqualTo(id));
				Assert.That(results[1].data[0].cnt.count, Is.EqualTo(1));
				Assert.That(results[1].data[0].cnt.percents, Is.EqualTo(100));
				Assert.That(results[1].data[0].x.hours, Is.EqualTo(now.Hour));
				Assert.That(results[1].data[0].x.minutes, Is.EqualTo(now.Minute));
			}
		}

		[Test]
		public void NestedGroupByHavingOnOuterKeyWithoutToList([IncludeDataSources(true, TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<TestAggregateTable>();

			var id  = TestData.Guid1;
			var id2 = TestData.Guid2;

			var now = TestData.DateTimeOffsetUtc;
			var tz  = "UTC";

			db.Insert(new TestAggregateTable()
			{
				Id          = id,
				ReferenceId = null,
				DateTime    = now
			});

			db.Insert(new TestAggregateTable()
			{
				Id          = id2,
				ReferenceId = id,
				DateTime    = now
			});

			var results = db
				.GetTable<TestAggregateTable>()
				.GroupBy(_ => new
				{
					key   = (Guid?)_.Reference!.Id,
					sort  = _.ReferenceId,
				})
				.Select(_ => _.Key)
				.OrderBy(_ => _.sort)
				.Select(group => new
				{
					data = db.GetTable<TestAggregateTable>()
						.GroupBy(_ => new
						{
							id    = new { _.Id },
							group = _.Reference!.Id,
							key   = new
							{
								hours   = ByHour(_.DateTime, tz),
								minutes = ByMinute(_.DateTime, tz)
							}
						})
						.Having(_ => _.Key.group == group.key)
						.Select(_ => new
						{
							id        = _.Key.id.Id,
							reference = (Guid?)_.Key.group,
							cnt = new
							{
								count    = _.LongCount(),
								percents = CountPercents()
							},
							x = _.Key.key
						})
						.OrderByDescending(_ => _.cnt.count)
						.ToList()
				}).ToList();

			Assert.That(results, Has.Count.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].data, Has.Count.EqualTo(1));
				Assert.That(results[1].data, Has.Count.EqualTo(1));
				Assert.That(results[0].data[0].id, Is.EqualTo(id));
				Assert.That(results[0].data[0].reference, Is.Null);
				Assert.That(results[0].data[0].cnt.count, Is.EqualTo(1));
				Assert.That(results[0].data[0].cnt.percents, Is.EqualTo(100));
				Assert.That(results[0].data[0].x.hours, Is.EqualTo(now.Hour));
				Assert.That(results[0].data[0].x.minutes, Is.EqualTo(now.Minute));

				Assert.That(results[1].data[0].id, Is.EqualTo(id2));
				Assert.That(results[1].data[0].reference, Is.EqualTo(id));
				Assert.That(results[1].data[0].cnt.count, Is.EqualTo(1));
				Assert.That(results[1].data[0].cnt.percents, Is.EqualTo(100));
				Assert.That(results[1].data[0].x.hours, Is.EqualTo(now.Hour));
				Assert.That(results[1].data[0].x.minutes, Is.EqualTo(now.Minute));
			}
		}

		[Sql.Expression("COUNT_BIG(*) * 100E0 / SUM(COUNT_BIG(*)) OVER()", ServerSideOnly = true, Precedence = Precedence.Multiplicative, IsWindowFunction = true)]
		static double CountPercents()
		{
			throw new ServerSideOnlyException(nameof(CountPercents));
		}

		[Sql.Expression("DATEPART(minute, {0} AT TIME ZONE {1})", ServerSideOnly = true, IsNullable = Sql.IsNullableType.SameAsFirstParameter)]
		static int? ByMinute(DateTimeOffset? datetime, string tzId)
		{
			return datetime.HasValue ? ByMinute(datetime.Value, tzId) : null;
		}

		[Sql.Expression("DATEPART(hour, {0} AT TIME ZONE {1})", ServerSideOnly = true, IsNullable = Sql.IsNullableType.SameAsFirstParameter)]
		static int? ByHour(DateTimeOffset? datetime, string tzId)
		{
			return datetime.HasValue ? ByHour(datetime.Value, tzId) : null;
		}

		[Table]
		public class TestAggregateTable
		{
			[Column]
			public Guid Id { get; set; }

			[Column]
			public Guid? ReferenceId { get; set; }

			[Column]
			public DateTimeOffset? DateTime { get; set; }

			[Association(ThisKey = nameof(ReferenceId), OtherKey = nameof(Id), CanBeNull = true)]
			public TestAggregateTable? Reference { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2821")]
		public void GroupBySelfJoinOnMaxCompositeKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var currentDate = TestData.DateTime;

			var query = db.Types2
				.Where(o => (o.DateTimeValue ?? o.DateTimeValue2) <= currentDate && (!o.DateTimeValue2.HasValue || o.DateTimeValue2.Value >= currentDate));

			query = from allowance in query
					join t in (from x in query
							   group x by x.ID into grp
							   select new
							   {
								   ID = grp.Key,
								   DateTimeValue2 = grp.Max(x => x.DateTimeValue2)
							   })
					on new { allowance.ID, allowance.DateTimeValue2 } equals new { t.ID, t.DateTimeValue2 }
					select allowance;

			query = query = query.OrderBy(x => x.DateTimeValue2);

			var result = query.ToList();
			Assert.That(result, Has.Count.EqualTo(12));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4349")]
		public void GroupByConstantKeyOrderByConditional([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(f1 => new { A = 0, B = f1.ParentID })
				.GroupBy(r => new { r.A, r.B })
				.Select(g => new
				{
					A = g.Key.A == 0 ? 0 : 1,
					g.Key.B
				})
				.OrderBy(i => i.A);

			query.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3486")]
		public void GroupByCompositeKeySingleSelect([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = (
				from t in db.Person
				group t by new { t.FirstName, t.LastName } into gr
				select new
				{
					gr.Key.FirstName,
					gr.Key.LastName,
					Sum = gr.Sum(it => it.ID)
				});

			query.ToList();

			db.LastQuery!.ShouldContain("SELECT", Exactly.Once());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3486")]
		public void GroupByCompositeKeyLetSingleSelect([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = (
				from t in db.Person
				group t by new { t.FirstName, t.LastName } into gr
				let common = gr.Key
				select new
				{
					common.FirstName,
					common.LastName,
					Sum = gr.Sum(it => it.ID)
				});

			query.ToList();

			db.LastQuery!.ShouldContain("SELECT", Exactly.Once());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3250")]
		public void GroupByConstantKeyHavingCountMessage([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = from s in db.Person
						where s.LastName != "ERROR"
						group s by 1 into g
						where g.Count() > 0
						select new
						{
							Message = $"{g.Count()} items have not been processed, e.g. #{g.Min(x => x.ID)}."
						};

			query.ToList();

			db.LastQuery!.ShouldContain("SELECT", Exactly.Twice());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3250")]
		public void HavingCountWithoutGroupBy([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = db.Person
				.Where(s => s.LastName != "ERROR")
				.Having(_ => Sql.Ext.Count().ToValue() > 0)
				.Select(s => new
				{
					Message = $"{ Sql.Ext.Count().ToValue() } items have not been processed, e.g. #{ Sql.Ext.Min(s.ID).ToValue() }.",
				});

			query.ToList();

			db.LastQuery!.ShouldContain("SELECT", Exactly.Once());
		}

		[Test]
		public void HavingKeyIsNullOrNotEqual([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var results = db
				.GetTable<Person>()
				.GroupBy(_ => _.MiddleName)
				.Having(_ => _.Key == null || _.Key != "Unknown")
				.Select(_ => new { _.Key, Count = Sql.Ext.Count().ToValue() })
				.ToList();

			var nullValue = results.SingleOrDefault(r => r.Key == null);
			var koValue   = results.SingleOrDefault(r => r.Key == "Ko");
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results, Has.Count.EqualTo(2));
				Assert.That(nullValue, Is.Not.Null);
				Assert.That(nullValue!.Count, Is.EqualTo(3));
				Assert.That(koValue, Is.Not.Null);
			}

			Assert.That(koValue.Count, Is.EqualTo(1));
		}

		[Test]
		public void GroupByDuplicateKeyMembersWithOrderAndTake([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.GetTable<Person>()
				.GroupBy(r => new
				{
					key = r.ID,
					sort = r.ID,
				})
				.Select(r => new
				{
					Key = r.Key.key,
					Sort = r.Key.sort,
					label = "label"
				})
				.OrderBy(r => r.Sort)
				.Take(100)
				.ToList();
		}

		[Test]
		public void GroupByDuplicateKeyMembersLongCount([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.GetTable<Person>()
				.GroupBy(r => new
				{
					key = r.ID,
					sort = r.ID,
				})
				.Select(r => new
				{
					Key = r.Key.key,
					Sort = r.Key.sort,
					label = "label"
				})
				.LongCount();
		}

		[Test]
		public void GroupingByCondition([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var children = 
				from c in db.Child
				let isValueAvailable = c.ChildID % 2 == 0
				select new
				{
					KeyValue = isValueAvailable ? new { Value = (int?)c.ParentID } :new { Value = (int?)null },
					Data     = c.ChildID % 3
				};

			var query =
				from c in children
				where c.KeyValue.Value != null
				group c by c.KeyValue into g
				select new
				{
					Key = g.Key,
					Count = g.Count()
				};

			AssertQuery(query);
		}

		[Test]
		public void GroupingByConditionAndProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var children = 
				from c in db.Child
				let isValueAvailable = c.ChildID % 2 == 0
				select new
				{
					KeyValue = isValueAvailable ? new { Value = (int?)c.ParentID } :new { Value = (int?)null },
					Data     = c.ChildID % 3
				};

			var query =
				from c in children
				group c by c.KeyValue.Value into g
				select new
				{
					Key = g.Key,
					Count = g.Count()
				};

			AssertQuery(query);
		}

		[Test]
		public void GroupByFilterWithBetweenOfAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				group p by new { p.FirstName } into g
				where Sql.NotBetween(g.Sum(x => x.ID), 2, 3)
				select new
				{
					g.Key.FirstName,
					InRange = Sql.Between(g.Max(x => x.ID), 1, 3),
				};

			AssertQuery(query);
		}

		[Test]
		public void GroupByBetweenFilterWithNotBetweenOfAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				group p by new { p.FirstName } into g
				where Sql.Between(g.Sum(x => x.ID), 1, 2)
				select new
				{
					g.Key.FirstName,
					OutOfRange = Sql.NotBetween(g.Max(x => x.ID), 2, 3),
				};

			AssertQuery(query);
		}

		[Test]
		public void GroupByFilterWithBetweenOfKeyAndRowValues([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				group p by new { p.FirstName } into g
				where Sql.NotBetween(g.Sum(x => x.ID), 2, 2)
				select new
				{
					g.Key.FirstName,
					KeyInRange  = Sql.Between(g.Key.FirstName, "A", "Jo"),
					RowsInRange = g.Count(x => Sql.Between(x.ID, 3, 4)),
				};

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[Test]
		public void FilterByOrderedLimitedGroupBy([DataSources] string context)
		{
			using var db  = GetDataContext(context);

			var grp =
			(
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					ParentID = g.Key,
					Max      = g.Max(x => x.ChildID)
				}
				into g
				orderby g.Max descending
				select g
			)
			.Take(2);

			var query =
				from t in db.Child
				where t.ParentID.In(grp.Select(x => x.ParentID))
				select t;

			AssertQuery(query);
		}

		[Test]
		public void InsertFirstFromGroup([DataSources(false, TestProvName.AllFirebird, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			using var t1 = db.CreateTempTable("temp_table_1", [new { ID = 1, Value = "Value"}], ed => ed.Property(r => r.ID).IsPrimaryKey(), tableOptions: TableOptions.None);
			using var t2 = db.CreateTempTable("temp_table_2",
				from c in t1
				group c by c.ID into gr
				select new
				{
					gr.First().Value,
				}, ed => ed.Property(r => r.Value).IsPrimaryKey().IsNotNull().HasLength(50), tableOptions: TableOptions.None);
		}

		static class GroupByInnerJoinProjectionTables
		{
			public sealed class CustomerPrice
			{
				[PrimaryKey] public int CustomerId { get; set; }
				[PrimaryKey] public int FinalCustomerId { get; set; }
				public bool IsActive { get; set; }
				public decimal Price { get; set; }
			}

			public sealed class Inventory
			{
				[PrimaryKey] public int CustomerId { get; set; }
				public decimal Volume { get; set; }
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5070")]
		public void GroupByInnerJoinProjectionWithNullIf([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<GroupByInnerJoinProjectionTables.CustomerPrice>();
			using var t2 = db.CreateLocalTable<GroupByInnerJoinProjectionTables.Inventory>();

			var forceInactive = true;

			var query = t2
				.InnerJoin(
					t1,
					(v, p) => v.CustomerId == p.CustomerId,
					(v, p) => new
					{
						FinalCustomerId = Sql.NullIf(p.FinalCustomerId, 0) ?? p.CustomerId,
						IsActive = forceInactive ? false : p.IsActive,
						Amount = v.Volume * p.Price
					})
				.GroupBy(t => new { t.FinalCustomerId, t.IsActive })
				.Select(t => new
				{
					t.Key.FinalCustomerId,
					t.Key.IsActive,
					Amount = t.Sum(x => x.Amount)
				});

			query.ToArray();
		}

		static class JoinConditionNullabilityPreservedTables
		{
			public sealed class MainTable
			{
				[PrimaryKey] public int Id { get; set; }
				public int? FK { get; set; }

				[Association(ThisKey = nameof(FK), OtherKey = nameof(Ref1.Id), CanBeNull = true)]
				public Ref1 Ref => throw new InvalidOperationException();

				public static readonly MainTable[] Data =
				[
					new () { Id = 1 },
				];
			}

			public sealed class Ref1
			{
				[PrimaryKey] public int Id { get; set; }

				[Association(ThisKey = nameof(Id), OtherKey = nameof(Ref2.FK), CanBeNull = true)]
				public Ref2 Ref => throw new InvalidOperationException();
			}

			public sealed class Ref2
			{
				[PrimaryKey] public int Id { get; set; }
				public int? FK { get; set; }
				public int? Prop { get; set; }

				public static readonly Ref2[] Data =
				[
					new () { Id = 1 },
					new () { Id = 2 },
				];
			}
		}

		[Test(Description = "Reported issue")]
		public void TestJoinConditionNullabilityPreserved([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable(JoinConditionNullabilityPreservedTables.MainTable.Data);
			using var t2 = db.CreateLocalTable<JoinConditionNullabilityPreservedTables.Ref1>();
			using var t3 = db.CreateLocalTable(JoinConditionNullabilityPreservedTables.Ref2.Data);

			_ = t1.Where(r => r.Id == 1).Select(r => r.Ref.Ref.Prop).SingleOrDefault();
		}

		static class GroupByFirstReferenceTables
		{
			[Table]
			public sealed class TestTable
			{
				[PrimaryKey]
				public int Id { get; set; }

				[Column, NotNull]
				public string Name { get; set; } = string.Empty;

				[Column]
				public int ReferenceId { get; set; }

				[Association(ThisKey = nameof(ReferenceId), OtherKey = nameof(Reference.Id), CanBeNull = false)]
				public Reference Reference { get; set; } = null!;
			}

			[Table]
			public sealed class Reference
			{
				[PrimaryKey]
				public int Id { get; set; }

				[Column, NotNull]
				public string Name { get; set; } = string.Empty;
			}
		}

		[ThrowsRequiredOuterJoins(TestProvName.AllNativeAccess, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3, TestProvName.AllSybase)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5317")]
		public void GroupByFirstReferenceAfterGroupJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<GroupByFirstReferenceTables.TestTable>();
			using var tr = db.CreateLocalTable<GroupByFirstReferenceTables.Reference>();

			var query = from t1 in tb.LoadWith(x => x.Reference) // for AssertQuery
						join t2 in tb on t1.Id equals t2.Id into g
						from t2 in g.DefaultIfEmpty()
						group new { t1 } by t1.Id into g
						select new
						{
							ReferenceName = g.First().t1.Reference.Name
						};

			AssertQuery(query);
		}

		sealed class GroupByKeyValueTable
		{
			[PrimaryKey]
			public int Id    { get; set; }
			public int Key   { get; set; }
			public int Value { get; set; }

			public static readonly GroupByKeyValueTable[] Data =
			[
				new() { Id = 1, Key = 2, Value = 1 },
				new() { Id = 2, Key = 2, Value = 2 },
				new() { Id = 3, Key = 2, Value = 3 },
				new() { Id = 4, Key = 2, Value = 4 },
				new() { Id = 5, Key = 1, Value = 5 },
				new() { Id = 6, Key = 1, Value = 6 },
				new() { Id = 7, Key = 1, Value = 7 },
				new() { Id = 8, Key = 1, Value = 8 },
				new() { Id = 9, Key = 3, Value = 9 },
				new() { Id = 10, Key = 3, Value = 10 },
				new() { Id = 11, Key = 3, Value = 11 },
				new() { Id = 12, Key = 3, Value = 12 },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5327")]
		public void GroupByOrderByAggregateSelectKey([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(GroupByKeyValueTable.Data);

			var query = tb
				.Select(c => new { c.Key, c.Value })
				.GroupBy(c => c.Key)
				.Select(c => new { c.Key, Sum = c.Sum(d => d.Value)})
				.OrderByDescending(c => c.Sum)
				.Select(c => c.Key);

			AssertQuery(query);
			Assert.That(query.GetSelectQuery().Select.OrderBy.IsEmpty, Is.Not.True);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5327")]
		public void GroupByOrderByAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(GroupByKeyValueTable.Data);

			var query = tb
				.Select(c => new { c.Key, c.Value})
				.GroupBy(c => c.Key)
				.Select(c => new { c.Key, Sum = c.Sum(d => d.Value)})
				.OrderByDescending(c => c.Sum);

			AssertQuery(query);
			Assert.That(query.GetSelectQuery().Select.OrderBy.IsEmpty, Is.Not.True);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupByPredicateExtensionFilterWithServerSideProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				group p.ID by new { p.FirstName } into g
				where Sql.NotBetween(g.Sum(), 2, 3)
				select Sql.Length(g.Key.FirstName);

			AssertQuery(query, EqualityComparer<int?>.Default);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupByFilterWithFunctionsOfGroupValues([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				group p by new { p.FirstName } into g
				where Sql.NotBetween(g.Sum(x => x.ID), 2, 3)
				select new
				{
					KeyLength = Sql.Length(g.Key.FirstName),
					MaxLength = Sql.Length(g.Max(x => x.LastName)),
					KeyRange  = Sql.Between(g.Key.FirstName, "A", "K"),
				};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupByScalarKeyFilterWithServerSideProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				group p.ID by p.FirstName into g
				where Sql.NotBetween(g.Sum(), 2, 3)
				select Sql.Length(g.Key);

			AssertQuery(query, EqualityComparer<int?>.Default);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupByScalarKeyFilterWithExtensionsOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				where Sql.NotBetween(g.Count(), 2, 3)
				select new
				{
					g.Key,
					Doubled = Sql.Expr<int>($"{g.Key} * 2"),
					InRange = Sql.Between(g.Key, 2, 4),
				};

			var expected =
				from c in Child
				group c by c.ParentID into g
				where g.Count() < 2 || g.Count() > 3
				select new
				{
					g.Key,
					Doubled = g.Key * 2,
					InRange = g.Key >= 2 && g.Key <= 4,
				};

			AreEqual(expected, query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupByFilterWithRawSqlOfCompositeKeyMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from p in Person
				group p by new { p.FirstName } into g
				where g.Sum(x => x.ID) < 2 || g.Sum(x => x.ID) > 3
				select g.Key.FirstName,
				from p in db.Person
				group p by new { p.FirstName } into g
				where Sql.NotBetween(g.Sum(x => x.ID), 2, 3)
				select Sql.Expr<string>($"{g.Key.FirstName}"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupByHavingWithFunctionsOfGroupValues([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				group p by p.FirstName into g
				where Sql.Lower(g.Key) == "john" || Sql.Length(g.Max(x => x.LastName)) > 6
				select new { g.Key, Count = g.Count() };

			AssertQuery(query);
		}

		[Table]
		sealed class BinaryGroupItem
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column]     public string? Name  { get; set; }
			[Column]     public byte[]? Value { get; set; }

			public static readonly BinaryGroupItem[] Data =
			[
				new() { Id = 1, Name = "a", Value = [1, 2]    },
				new() { Id = 4, Name = "a", Value = [1, 2, 3] },
				new() { Id = 2, Name = "b", Value = [7]       },
			];
		}

		// The placement is engine behaviour, the same on every provider; MAX over a binary column is not portable.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupByFilterWithFunctionOfBinaryAggregate([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(BinaryGroupItem.Data);

			var query =
				from r in tb
				group r by r.Name into g
				where Sql.NotBetween(g.Sum(x => x.Id), 2, 3)
				select Sql.Length(g.Max(x => x.Value));

			var lengths = query.ToArray();

			lengths.ShouldBe([3]);
		}

		// The grouping's query computes an aggregate from the rows it groups. One whose input reads another aggregate of
		// the group, or a source joined beside the grouping, is read from the group's rows in a subquery of its own.
		// The builder decides that, so SQLite is enough; the window test runs the subquery on the other providers.
		[Test]
		public void AggregateReadingOutsideTheGroup([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var nested =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID > g.Average(x => x.ChildID)),
				};

			var joined =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID > p.Value1),
				};

			var crossed =
				from p in db.Parent
				from g in db.Child.GroupBy(c => c.ParentID)
				where g.Key == p.ParentID
				select new
				{
					p.ParentID,
					Sum = g.Sum(c => c.ChildID + p.ParentID),
				};

			var ordered =
				from c in db.Child
				group c by c.ParentID into g
				orderby g.Count(c => c.ChildID > g.Average(x => x.ChildID)), g.Key
				select g.Key;

			// The sequence reaches the grouping through a let, and its filter stays on the group's rows.
			var filtered =
				from p in db.Parent
				join g in db.Child.GroupBy(c => c.ParentID) on p.ParentID equals g.Key
				let big = g.Where(c => c.ChildID > 20)
				select new
				{
					p.ParentID,
					Count = big.Count(c => c.ChildID > p.Value1),
				};

			var having =
				from c in db.Child
				group c by c.ParentID into g
				where g.Count(c => c.ChildID > g.Average(x => x.ChildID)) > 1
				select g.Key;

			var otherAggregates =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Min     = g.Min(c => c.ChildID - g.Count()),
					Max     = g.Max(c => c.ChildID - g.Count()),
					Average = g.Average(c => c.ChildID - g.Count()),
				};

			var aggregatedString =
				from p in db.Person
				group p by p.Gender into g
				select new
				{
					g.Key,
					Names = g
						.Where(p => p.ID >= g.Average(x => x.ID))
						.StringAggregate(",", p => p.FirstName)
						.OrderBy(p => p.FirstName)
						.ToValue(),
				};

			var expectedStrings = Person
				.GroupBy(p => p.Gender)
				.Select(g => new
				{
					g.Key,
					Names = string.Join(",", g
						.Where(p => p.ID >= g.Average(x => x.ID))
						.Select(p => p.FirstName)
						.OrderBy(n => n, StringComparer.Ordinal)),
				})
				.OrderBy(r => r.Key);

			var expectedOrder = Child
				.GroupBy(c => c.ParentID)
				.OrderBy(g => g.Count(c => c.ChildID > g.Average(x => x.ChildID)))
				.ThenBy(g => g.Key)
				.Select(g => g.Key);

			AssertQuery(nested);
			AssertQuery(joined);
			AssertQuery(crossed);
			AssertQuery(filtered);
			AssertQuery(having);
			AssertQuery(otherAggregates);

			AssertQuery(ordered)
				.ShouldBe(expectedOrder);

			aggregatedString
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expectedStrings);
		}

		// Providers that cannot order by a subquery read such an aggregate in a query of its own first.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void OrderByAggregateReadingOutsideTheGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var nested =
				from c in db.Child
				group c by c.ParentID into g
				orderby g.Count(c => c.ChildID < g.Max(x => x.ChildID)) descending, g.Key
				select g.Key;

			var joined =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				orderby g.Count(c => c.ChildID > p.Value1) descending, g.Key
				select g.Key;

			var expectedNested = Child
				.GroupBy(c => c.ParentID)
				.OrderByDescending(g => g.Count(c => c.ChildID < g.Max(x => x.ChildID)))
				.ThenBy(g => g.Key)
				.Select(g => g.Key);

			var expectedJoined = Child
				.GroupBy(c => c.ParentID)
				.Join(Parent, g => g.Key, p => p.ParentID, (g, p) => new { g.Key, Count = g.Count(c => c.ChildID > p.Value1) })
				.OrderByDescending(r => r.Count)
				.ThenBy(r => r.Key)
				.Select(r => r.Key);

			AssertQuery(nested)
				.ShouldBe(expectedNested);

			AssertQuery(joined)
				.ShouldBe(expectedJoined);
		}

		// Native Access takes no aggregate of the outer query inside a subquery.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Cannot have aggregate function in WHERE clause")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Cannot have aggregate function in WHERE clause")]
		public void FilterByAggregateReadingAggregateOfTheGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				where g.Count(c => c.ChildID < g.Max(x => x.ChildID)) > 1
				select g.Key;

			AssertQuery(query);
		}

		// Keyed by a constant, the grouping's query has no GROUP BY, and returns one row only while it selects an aggregate. The
		// aggregates read from the group's rows leave it without one of its own.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void AggregateReadingOutsideTheGroupKeyedByConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var key = 1;

			var crossed =
				from p in db.Parent
				from g in db.Child.GroupBy(c => 1)
				select new
				{
					p.ParentID,
					Count = g.Count(c => c.ChildID > p.Value1),
				};

			var keyedByVariable =
				from p in db.Parent
				from g in db.Child.GroupBy(c => key)
				select new
				{
					p.ParentID,
					g.Key,
					Count = g.Count(c => c.ChildID > p.Value1),
				};

			var optional =
				from p in db.Parent
				from g in db.Child
					.GroupBy(c => 1)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = g.Count(c => c.ChildID > p.Value1),
				};

			var joined =
				from g in db.Child.GroupBy(c => 1)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					p.ParentID,
					Count = g.Count(c => c.ChildID > p.Value1),
				};

			var filtered =
				from p in db.Parent
				from g in db.Child.GroupBy(c => 1)
				where g.Count(c => c.ChildID > p.Value1) > 0
				select p.ParentID;

			AssertQuery(crossed);
			AssertQuery(keyedByVariable);
			AssertQuery(optional);
			AssertQuery(joined);
			AssertQuery(filtered);
		}

		// A group keyed by a constant is always there, so its items are loaded without a test for it: the test would count the rows,
		// which makes a group of an empty table and leaves a page of the items to a lateral join. The builder decides both, so
		// SQLite is enough.
		[Test]
		public void ItemsOfAGroupKeyedByConstant(
			[IncludeDataSources(TestProvName.AllSQLite)] string               context,
			[Values]                                     EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseGuardGrouping(false));

			var page =
				from c in db.Child
				group c by 1 into g
				select new
				{
					Total = g.Count(),
					Page  = g
						.OrderBy(c => c.ChildID)
						.Skip(2)
						.Take(3)
						.ToList(),
				};

			var empty =
				from c in db.Child
				where c.ChildID < 0
				group c by 1 into g
				select new
				{
					g.Key,
					Items = g.ToList(),
				};

			AssertQuery(page);
			AssertQuery(empty);
		}

		// The same over the rows of one parent. A parent without rows has no group: the query of the grouping returns a row for it
		// still, which counts none. SQLite reads the group's rows, the other two compute the aggregate in a lateral join.
		[Test]
		public void CorrelatedGroupKeyedByConstantReadsNullForAMissingGroup(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL93Plus, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from g in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => 1)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Sum = (int?)g.Sum(c => c.ChildID + p.ParentID),
				};

			// Written out: AssertQuery's in-memory side reads 0, not NULL, for a missing group.
			var expected =
				from p in Parent
				let items = Child
					.Where(c => c.ParentID == p.ParentID)
					.ToList()
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Sum = items.Count == 0 ? null : (int?)items.Sum(c => c.ChildID + p.ParentID),
				};

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// A subquery reads an aggregate of the groups as a column of the grouping's query. Merged into the query around it, the
		// aggregate would stand inside the subquery, and the GROUP BY it needs would be lost.
		[ActiveIssue(Configuration = TestProvName.AllAccessLibRed, ErrorMessage = "Column 'g_3.Key_1' was not found",
			Details = "The subquery is moved into the source of the ordered query, where the group key it reads keeps the alias of that query; measured on Access.LibRed.Accdb/Mdb")]
		[ActiveIssue(Configuration = TestProvName.AllAccessOdbc, ErrorMessage = "Too few parameters. Expected 1",
			Details = "The out-of-scope alias is read by Access as a parameter; measured on Access.Ace.Odbc")]
		[ActiveIssue(Configuration = TestProvName.AllAccessOleDb, ErrorMessage = "No value given for one or more required parameters",
			Details = "The out-of-scope alias is read by Access as a parameter")]
		[ActiveIssue(Configuration = TestProvName.AllDB2, ErrorMessage = "42703",
			Details = "The moved subquery reads the alias of the query around it; measured on DB2")]
		[ActiveIssue(Configuration = TestProvName.AllInformix, ErrorMessage = "SQL0217W",
			Details = "The moved subquery reads the alias of the query around it; measured on Informix.DB2")]
		[ActiveIssue(Configuration = TestProvName.AllSybase, ErrorMessage = "The column prefix 'g_3' does not match",
			Details = "The moved subquery reads the alias of the query around it; measured on Sybase.Managed")]
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void SubQueryOfOrderByReadsGroupAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				orderby db.Child.Count(c => c.ParentID == g.Key && c.ChildID < g.Max(x => x.ChildID)) descending, g.Key
				select g.Key;

			var expected = Child
				.GroupBy(c => c.ParentID)
				.OrderByDescending(g => g.Count(c => c.ChildID < g.Max(x => x.ChildID)))
				.ThenBy(g => g.Key)
				.Select(g => g.Key);

			AssertQuery(query)
				.ShouldBe(expected);
		}

		[ActiveIssue(Configuration = TestProvName.AllNativeAccess, ErrorMessage = "Cannot have aggregate function in WHERE clause",
			Details = "Access takes no aggregate of the outer query inside a subquery; measured on Access.Ace.Odbc")]
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void SubQueryReadsGroupAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var filtered =
				from c in db.Child
				group c by c.ParentID into g
				where db.Child.Count(c => c.ParentID == g.Key && c.ChildID < g.Max(x => x.ChildID)) > 1
				select g.Key;

			var selected =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Count = db.Child.Count(c => c.ParentID == g.Key && c.ChildID < g.Max(x => x.ChildID)),
				};

			AssertQuery(filtered);
			AssertQuery(selected);
		}

		// Only the sequence of the call becomes the group's rows; a lambda of the call still reads the group, its key included.
		// `g` is the parameter of one selector here, so every read of it is the same node. The builder decides that, so SQLite
		// is enough.
		[Test]
		public void AggregateReadingTheKeyAndOutsideTheGroup([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var nested = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					g.Key,
					Predicate = g.Count(c => c.ChildID > g.Average(x => x.ChildID) && c.ChildID > g.Key * 10),
					Selector  = g.Sum(c => c.ChildID > g.Average(x => x.ChildID) ? g.Key : 1),
					Filter    = g
						.Where(c => c.ChildID > g.Key * 10)
						.Count(c => c.ChildID > g.Average(x => x.ChildID)),
					Sequence  = ((IEnumerable<Child>)g)
						.Count(c => c.ChildID > g.Average(x => x.ChildID)),
				});

			var joined = db.Child
				.GroupBy(c => c.ParentID)
				.Join(db.Parent, g => g.Key, p => p.ParentID, (g, p) => new
				{
					g.Key,
					Predicate = g.Count(c => c.ChildID > p.ParentID * 10 && c.ChildID > g.Key * 10 + 1),
					Selector  = g.Sum(c => c.ChildID > p.ParentID * 10 + 1 ? g.Key : 1),
					Filter    = g
						.Where(c => c.ChildID > g.Key * 10 + 1)
						.Count(c => c.ChildID > p.ParentID * 10),
				});

			AssertQuery(nested);
			AssertQuery(joined);
		}

		// Whether the grouping's query can compute an aggregate does not depend on the aggregates built before it, or on how
		// deep it is read. SQLite reads them in subqueries; the providers with a lateral join could correlate the grouping.
		[Test]
		public void AggregatesReadingOutsideTheGroupInAnyOrder([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL93Plus, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var nestedFirst =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID * 5 > g.Sum(d => d.ChildID + p.ParentID)),
					Sum   = g.Sum(c => c.ChildID + p.ParentID),
				};

			var nestedLast =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					g.Key,
					Sum   = g.Sum(c => c.ChildID + p.ParentID),
					Count = g.Count(c => c.ChildID * 5 > g.Sum(d => d.ChildID + p.ParentID)),
				};

			var threeLevels =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID > g.Max(d => d.ChildID + p.ParentID - g.Min(e => e.ChildID + p.ParentID))),
				};

			// Another grouping, inside the lambda, reads the joined row as a correlation and computes its aggregate itself.
			var otherGrouping =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID + p.ParentID * 10 > db.Child
						.GroupBy(x => x.ParentID)
						.Select(h => h.Min(x => x.ChildID + p.ParentID))
						.Max()),
				};

			AssertQuery(nestedFirst);
			AssertQuery(nestedLast);
			AssertQuery(threeLevels);
			AssertQuery(otherGrouping);
		}

		// A subquery in the lambda is a query of its own, so what it reads decides, not the column it returns. The same
		// providers as above.
		[Test]
		public void AggregatesReadingSubQueriesOutsideTheGroup([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL93Plus, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var joined =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					g.Key,
					Count  = g.Count(c => c.ChildID % 10 > db.Child.Count(x => x.ParentID == p.ParentID) - 2),
					Sum    = g
						.Where(c => c.ChildID % 10 > db.Child.Count(x => x.ParentID == p.ParentID) - 2)
						.Sum(c => c.ChildID),
					Total  = g.Sum(c => c.ChildID + p.ParentID),
					OwnRow = g.Count(c => c.ChildID % 10 > db.Child.Count(x => x.ParentID == c.ParentID) - 1),
				};

			var aggregate =
				from g in db.Child.GroupBy(c => c.ParentID)
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID % 10 >= db.Child.Count(x => x.ChildID < g.Max(y => y.ChildID)) % 5),
				};

			// The second aggregate meets the subquery already translated for the first one.
			var twice =
				from g in db.Child.GroupBy(c => c.ParentID)
				join p in db.Parent on g.Key equals p.ParentID
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID > db.Child
						.Where(x => x.ParentID == p.ParentID)
						.OrderBy(x => x.ChildID)
						.Select(x => x.ChildID)
						.First()),
					Sum   = g.Sum(c => c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.OrderBy(x => x.ChildID)
						.Select(x => x.ChildID)
						.First()),
				};

			AssertQuery(joined);
			AssertQuery(aggregate);
			AssertQuery(twice);
		}

		// A subtotal row reads NULL for the parts of the key it sums over, so it has no key to find its rows by. The builder
		// refuses, so one provider is enough.
		[Test]
		public void AggregateReadingOutsideTheGroupOverGroupingSets([IncludeDataSources(TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var rollup =
				from c in db.Child
				group c by Sql.GroupBy.Rollup(new { c.ParentID }) into g
				select g.Count(c => c.ChildID > g.Average(x => x.ChildID));

			var cube =
				from c in db.Child
				group c by Sql.GroupBy.Cube(new { c.ParentID }) into g
				select g.Count(c => c.ChildID > g.Average(x => x.ChildID));

			var groupingSets =
				from c in db.Child
				group c by Sql.GroupBy.GroupingSets(new { Set1 = new { c.ParentID }, Set2 = new { } }) into g
				select g.Count(c => c.ChildID > g.Average(x => x.ChildID));

			var joined =
				from g in db.Child.GroupBy(c => Sql.GroupBy.Rollup(new { c.ParentID }))
				from p in db.Parent
				where p.ParentID == 1
				select g.Sum(c => c.ChildID + p.ParentID);

			foreach (var query in new[] { rollup, cube, groupingSets, joined })
				Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("ROLLUP, CUBE or GROUPING SETS"));
		}

		sealed record NullableGroupKey
		{
			public int? Value1 { get; init; }
			public int  Odd    { get; init; }
		}

		sealed record PositionalGroupKey(int? Value1, int Odd);

		// GROUP BY puts the NULL keys together, so an aggregate read from a group's rows in a subquery finds them by the key
		// with NULL matching NULL, whatever CompareNulls says about a comparison the query writes. The builder writes that
		// correlation, so SQLite is enough.
		[Test]
		public void NullKeyGroupReadsItsRows([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var counted =
				from p in db.Parent
				group p by p.Value1 into g
				select new
				{
					g.Key,
					Count = g.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			// The sequence reaches the grouping through a let.
			var filtered =
				from p in db.Parent
				group p by p.Value1 into g
				let big = g.Where(p => p.ParentID > 1)
				select new
				{
					g.Key,
					Count = big.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			var anonymousKey =
				from p in db.Parent
				group p by new { p.Value1, Odd = p.ParentID % 2 } into g
				select new
				{
					g.Key,
					Count = g.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			var recordKey =
				from p in db.Parent
				group p by new NullableGroupKey { Value1 = p.Value1, Odd = p.ParentID % 2 } into g
				select new
				{
					g.Key,
					Count = g.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			var positionalKey =
				from p in db.Parent
				group p by new PositionalGroupKey(p.Value1, p.ParentID % 2) into g
				select new
				{
					g.Key,
					Count = g.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			var tupleKey =
				from p in db.Parent
				group p by new ValueTuple<int?, int>(p.Value1, p.ParentID % 2) into g
				select new
				{
					g.Key.Item1,
					g.Key.Item2,
					Count = g.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			var stringKey =
				from p in db.Person
				group p by p.MiddleName into g
				select new
				{
					g.Key,
					Count = g.Count(p => p.ID >= g.Average(x => x.ID)),
				};

			// Parent has no primary key, so an entity key compares every column, Value1 included.
			var entityKey =
				from c in db.Child
				group c by c.Parent into g
				select new
				{
					g.Key!.ParentID,
					Count = g.Count(c => c.ChildID >= g.Average(x => x.ChildID)),
				};

			// A key typed int is NULL in SQL for a parent without children, read through the optional side of the join.
			var outerJoinedKey =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				group p by c.ChildID into g
				select new
				{
					g.Key,
					Count = g.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			var selfKey =
				from p in db.Parent
				group p by p into g
				select new
				{
					g.Key.ParentID,
					Count = g.Count(p => p.ParentID >= g.Average(x => x.ParentID)),
				};

			// A row of a table joined by hand on the optional side is NULL for a person without a patient, and is compared by
			// its primary key, as an association is.
			var joinedEntityKey =
				from p in db.Person
				from pt in db.Patient
					.Where(pt => pt.PersonID == p.ID)
					.DefaultIfEmpty()
				group p by pt into g
				select new
				{
					PersonID = (int?)g.Key!.PersonID,
					Count    = g.Count(p => p.ID >= g.Average(x => x.ID)),
				};

			var groupJoinedEntityKey =
				from p in db.Person
				join pt in db.Patient on p.ID equals pt.PersonID into pts
				from pt in pts.DefaultIfEmpty()
				group p by pt into g
				select new
				{
					PersonID = (int?)g.Key!.PersonID,
					Count    = g.Count(p => p.ID >= g.Average(x => x.ID)),
				};

			var projectedPairKey =
				from x in
					from p in db.Person
					from pt in db.Patient
						.Where(pt => pt.PersonID == p.ID)
						.DefaultIfEmpty()
					select new { p, pt }
				group x.p by x.pt into g
				select new
				{
					PersonID = (int?)g.Key!.PersonID,
					Count    = g.Count(p => p.ID >= g.Average(x => x.ID)),
				};

			AssertQuery(counted);
			AssertQuery(filtered);
			AssertQuery(anonymousKey);
			AssertQuery(recordKey);
			AssertQuery(positionalKey);
			AssertQuery(tupleKey);
			AssertQuery(stringKey);
			AssertQuery(outerJoinedKey);

			// Written out: AssertQuery's in-memory side groups entities by reference, and has no row for a missing patient.
			var expectedByParent = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { ParentID = g.Key, Count = g.Count(c => c.ChildID >= g.Average(x => x.ChildID)) })
				.OrderBy(r => r.ParentID);

			var expectedByItself = Parent
				.Select(p => new { p.ParentID, Count = 1 })
				.OrderBy(r => r.ParentID);

			entityKey
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParent);

			selfKey
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByItself);

			var expectedByPatient = Person
				.GroupBy(p => Patient.Any(pt => pt.PersonID == p.ID) ? p.ID : (int?)null)
				.Select(g => new { PersonID = g.Key, Count = g.Count(p => p.ID >= g.Average(x => x.ID)) })
				.OrderBy(r => r.PersonID);

			joinedEntityKey
				.ToList()
				.OrderBy(r => r.PersonID)
				.ShouldBe(expectedByPatient);

			groupJoinedEntityKey
				.ToList()
				.OrderBy(r => r.PersonID)
				.ShouldBe(expectedByPatient);

			projectedPairKey
				.ToList()
				.OrderBy(r => r.PersonID)
				.ShouldBe(expectedByPatient);
		}

		sealed class ChildKeyProjection
		{
			public int ParentID { get; set; }
			public int ChildID  { get; set; }
		}

		sealed class PartlyMappedProjection
		{
			public int ParentID { get; set; }

			[NotColumn]
			public int ChildID { get; set; }
		}

		// A key compared part by part keeps what the equality compares: a row of a table by its primary key, or without one by
		// every column; a row of a set operation by every column, since both sides can return the same primary key; a projected
		// value whole, a nested part or a member it does not assign included. The builder writes that correlation, so SQLite is
		// enough.
		[Test]
		public void GroupKeyFindsItsRowsByItsWholeValue(
			[IncludeDataSources(TestProvName.AllSQLite)]                            string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]    CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var projected = db.Child
				.Select(c => new { c.ParentID, Sub = new { c.ChildID } });

			var partlyAssigned = db.Child
				.Select(c => new ChildKeyProjection { ParentID = c.ParentID });

			var nestedElement =
				from x in projected
				group x by x into g
				select new
				{
					g.Key.ParentID,
					g.Key.Sub.ChildID,
					Count = g.Count(x => x.Sub.ChildID >= g.Average(y => y.Sub.ChildID)),
				};

			var nestedMember =
				from x in db.Child.Select(c => new { Key = new { c.ParentID, Sub = new { c.ChildID } } })
				group x by x.Key into g
				select new
				{
					g.Key.ParentID,
					g.Key.Sub.ChildID,
					Count = g.Count(x => x.Key.Sub.ChildID >= g.Average(y => y.Key.Sub.ChildID)),
				};

			var nestedInCte =
				from x in projected.AsCte()
				group x by x into g
				select new
				{
					g.Key.ParentID,
					g.Key.Sub.ChildID,
					Count = g.Count(x => x.Sub.ChildID >= g.Average(y => y.Sub.ChildID)),
				};

			var partlyAssignedElement =
				from x in partlyAssigned
				group x by x into g
				select new
				{
					g.Key.ParentID,
					Count = g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			var partlyAssignedInCte =
				from x in partlyAssigned.AsCte()
				group x by x into g
				select new
				{
					g.Key.ParentID,
					Count = g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			var keyedEntity =
				from p in db.Patient
				group p by p.Person into g
				select new
				{
					g.Key.ID,
					Count = g.Count(p => p.PersonID >= g.Average(x => x.PersonID)),
				};

			// A row of a table reached through a join, not an association: Parent has no primary key, so every column.
			var joinedEntity =
				from c in db.Child
				join p in db.Parent on c.ParentID equals p.ParentID
				group c by p into g
				select new
				{
					g.Key.ParentID,
					Count = g.Count(c => c.ChildID >= g.Average(x => x.ChildID)),
				};

			// The second side returns the primary keys of the first, with another name.
			var concatenated =
				from p in db.Person
					.Concat(db.Person.Select(p => new Person { ID = p.ID, FirstName = "Other", LastName = p.LastName, MiddleName = p.MiddleName, Gender = p.Gender }))
				group p by p into g
				select new
				{
					g.Key.ID,
					g.Key.FirstName,
					Count = g.Count(p => p.ID >= g.Average(x => x.ID)),
				};

			// The second side assigns a member that is not a column, so the columns are not the whole value.
			var concatenatedPartlyMapped =
				from x in db.Child
					.Select(c => new PartlyMappedProjection { ParentID = c.ParentID })
					.Concat(db.Child.Select(c => new PartlyMappedProjection { ParentID = c.ParentID, ChildID = c.ChildID }))
				group x by x into g
				where g.Key.ChildID > 0
				select new
				{
					g.Key.ParentID,
					g.Key.ChildID,
					Count = g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			var expectedByChild = Child
				.Select(c => new { c.ParentID, c.ChildID, Count = 1 })
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID);

			var expectedByParentID = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { ParentID = g.Key, Count = g.Count() })
				.OrderBy(r => r.ParentID);

			var expectedByParent = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { ParentID = g.Key, Count = g.Count(c => c.ChildID >= g.Average(x => x.ChildID)) })
				.OrderBy(r => r.ParentID);

			var expectedByPerson = Patient
				.GroupBy(p => p.PersonID)
				.Select(g => new { ID = g.Key, Count = g.Count() })
				.OrderBy(r => r.ID);

			var expectedConcatenated = Person
				.SelectMany(p => new[] { p.FirstName, "Other" }, (p, name) => new { p.ID, FirstName = name, Count = 1 })
				.OrderBy(r => r.ID)
				.ThenBy(r => r.FirstName);

			nestedElement
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedByChild);

			nestedMember
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedByChild);

			nestedInCte
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedByChild);

			partlyAssignedElement
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParentID);

			partlyAssignedInCte
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParentID);

			keyedEntity
				.ToList()
				.OrderBy(r => r.ID)
				.ShouldBe(expectedByPerson);

			joinedEntity
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParent);

			concatenated
				.ToList()
				.OrderBy(r => r.ID)
				.ThenBy(r => r.FirstName)
				.ShouldBe(expectedConcatenated);

			concatenatedPartlyMapped
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedByChild);
		}

		// Grouping keys only, so no primary key.
		[Table("KeylessInheritance")]
		[InheritanceMapping(Code = 1, Type = typeof(KeylessBase))]
		[InheritanceMapping(Code = 2, Type = typeof(KeylessDerived))]
		class KeylessBase
		{
			[Column(IsDiscriminator = true)] public int     Kind { get; set; }
			[Column(Length = 50)]            public string? Name { get; set; }
		}

		sealed class KeylessDerived : KeylessBase
		{
			[Column] public int? Extra { get; set; }
		}

		// Without a primary key a row is compared by every column, and the root of a hierarchy has the columns of its derived
		// types too. The builder writes that correlation, so SQLite is enough.
		[Test]
		public void KeylessInheritanceRootKeyFindsItsRows(
			[IncludeDataSources(TestProvName.AllSQLite)] string       context,
			[Values]                                     CompareNulls compareNulls)
		{
			using var db    = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var table = db.CreateLocalTable<KeylessBase>();

			db.Insert(new KeylessBase { Kind = 1, Name = "base" });
			db.Insert(new KeylessBase { Kind = 1, Name = "base" });
			db.Insert(new KeylessBase { Kind = 1, Name = null });
			db.Insert(new KeylessDerived { Kind = 2, Name = "derived", Extra = 7 });
			db.Insert(new KeylessDerived { Kind = 2, Name = "derived", Extra = 8 });
			db.Insert(new KeylessDerived { Kind = 2, Name = "derived", Extra = null });

			var query =
				from x in table
				group x by x into g
				select new
				{
					g.Key.Name,
					((KeylessDerived)g.Key).Extra,
					Count = g.Count(x => x.Kind >= g.Average(y => y.Kind)),
				};

			query
				.ToList()
				.OrderBy(r => r.Name)
				.ThenBy(r => r.Extra)
				.ShouldBe(
				[
					new { Name = (string?)null, Extra = (int?)null, Count = 1 },
					new { Name = (string?)"base", Extra = (int?)null, Count = 2 },
					new { Name = (string?)"derived", Extra = (int?)null, Count = 1 },
					new { Name = (string?)"derived", Extra = (int?)7, Count = 1 },
					new { Name = (string?)"derived", Extra = (int?)8, Count = 1 },
				]);
		}

		static string JoinIds(IEnumerable<int> ids) => string.Join(",", ids.OrderBy(id => id));

		// The items of a group are loaded by its key, a NULL key included, whatever CompareNulls says about a comparison the
		// query writes. The builder writes that correlation, so SQLite is enough.
		[Test]
		public void NullKeyGroupLoadsItsItems(
			[IncludeDataSources(TestProvName.AllSQLite)] string               context,
			[Values]                                     CompareNulls         compareNulls,
			[Values]                                     EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseGuardGrouping(false));

			var loaded =
				from p in db.Parent
				group p by p.Value1 into g
				select new
				{
					g.Key,
					Items = g.ToList(),
				};

			var groups =
				from p in db.Parent
				group p by p.Value1;

			// Parent has no primary key, so an entity key compares every column, Value1 included.
			var entityLoaded =
				from c in db.Child
				group c by c.Parent into g
				select new
				{
					g.Key!.ParentID,
					Items = g.ToList(),
				};

			var expected = Parent
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Ids = JoinIds(g.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key);

			var expectedByParent = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { ParentID = g.Key, Ids = JoinIds(g.Select(c => c.ChildID)) })
				.OrderBy(r => r.ParentID);

			loaded
				.ToList()
				.Select(r => new { r.Key, Ids = JoinIds(r.Items.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key)
				.ShouldBe(expected);

			groups
				.ToList()
				.Select(g => new { g.Key, Ids = JoinIds(g.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key)
				.ShouldBe(expected);

			entityLoaded
				.ToList()
				.Select(r => new { r.ParentID, Ids = JoinIds(r.Items.Select(c => c.ChildID)) })
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParent);
		}

		// ClickHouse and YDB cannot correlate a subquery by an arbitrary condition, but load the items by a join on the key.
		[Test]
		public void NullKeyGroupLoadsItsItemsByJoin(
			[IncludeDataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string       context,
			[Values(CompareNulls.LikeClr, CompareNulls.LikeSql)]                  CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseGuardGrouping(false));

			var loaded =
				from p in db.Parent
				group p by p.Value1 into g
				select new
				{
					g.Key,
					Items = g.ToList(),
				};

			var expected = Parent
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Ids = JoinIds(g.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key);

			loaded
				.ToList()
				.Select(r => new { r.Key, Ids = JoinIds(r.Items.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key)
				.ShouldBe(expected);
		}

		// A key read through the optional side of a join is NULL in SQL where its type is not, and its group's items are loaded
		// with it. The builder writes that correlation, so SQLite is enough. The default strategy only: the keyed strategy
		// loads such a group without items and the union one throws (#6699).
		[Test]
		public void OuterJoinedKeyGroupLoadsItsItems(
			[IncludeDataSources(TestProvName.AllSQLite)] string       context,
			[Values]                                     CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.Default)
				.UseGuardGrouping(false));

			var intKey =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				group p by c.ChildID into g
				select new
				{
					g.Key,
					Items = g.ToList(),
				};

			var joinedEntityKey =
				from p in db.Person
				from pt in db.Patient
					.Where(pt => pt.PersonID == p.ID)
					.DefaultIfEmpty()
				group p by pt into g
				select new
				{
					PersonID = (int?)g.Key!.PersonID,
					Items    = g.ToList(),
				};

			var groupJoinedEntityKey =
				from p in db.Person
				join pt in db.Patient on p.ID equals pt.PersonID into pts
				from pt in pts.DefaultIfEmpty()
				group p by pt into g
				select new
				{
					PersonID = (int?)g.Key!.PersonID,
					Items    = g.ToList(),
				};

			var projectedPairKey =
				from x in
					from p in db.Person
					from pt in db.Patient
						.Where(pt => pt.PersonID == p.ID)
						.DefaultIfEmpty()
					select new { p, pt }
				group x.p by x.pt into g
				select new
				{
					PersonID = (int?)g.Key!.PersonID,
					Items    = g.ToList(),
				};

			var expected =
				from p in Parent
				from c in Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				group p by c?.ChildID ?? 0 into g
				orderby g.Key
				select new { g.Key, Ids = JoinIds(g.Select(p => p.ParentID)) };

			var expectedByPatient = Person
				.GroupBy(p => Patient.Any(pt => pt.PersonID == p.ID) ? p.ID : (int?)null)
				.Select(g => new { PersonID = g.Key, Ids = JoinIds(g.Select(p => p.ID)) })
				.OrderBy(r => r.PersonID);

			intKey
				.ToList()
				.Select(r => new { r.Key, Ids = JoinIds(r.Items.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key)
				.ShouldBe(expected);

			joinedEntityKey
				.ToList()
				.Select(r => new { r.PersonID, Ids = JoinIds(r.Items.Select(p => p.ID)) })
				.OrderBy(r => r.PersonID)
				.ShouldBe(expectedByPatient);

			groupJoinedEntityKey
				.ToList()
				.Select(r => new { r.PersonID, Ids = JoinIds(r.Items.Select(p => p.ID)) })
				.OrderBy(r => r.PersonID)
				.ShouldBe(expectedByPatient);

			projectedPairKey
				.ToList()
				.Select(r => new { r.PersonID, Ids = JoinIds(r.Items.Select(p => p.ID)) })
				.OrderBy(r => r.PersonID)
				.ShouldBe(expectedByPatient);
		}

		// The int key and the entity key by the strategies left out above, on SQLite as it is.
		[Test]
		[ActiveIssue(6699, Details = "The keyed strategy loads the group of a missing row without items, the union one reads its NULL key as an int.")]
		public void OuterJoinedKeyGroupLoadsItsItemsByOtherStrategies(
			[IncludeDataSources(TestProvName.AllSQLite)]                             string               context,
			[Values]                                                                 CompareNulls         compareNulls,
			[Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseGuardGrouping(false));

			var query =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				group p by c.ChildID into g
				select new
				{
					g.Key,
					Items = g.ToList(),
				};

			var expected =
				from p in Parent
				from c in Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				group p by c?.ChildID ?? 0 into g
				orderby g.Key
				select new { g.Key, Ids = JoinIds(g.Select(p => p.ParentID)) };

			var entityKey =
				from p in db.Person
				from pt in db.Patient
					.Where(pt => pt.PersonID == p.ID)
					.DefaultIfEmpty()
				group p by pt into g
				select new
				{
					PersonID = (int?)g.Key!.PersonID,
					Items    = g.ToList(),
				};

			var expectedByPatient = Person
				.GroupBy(p => Patient.Any(pt => pt.PersonID == p.ID) ? p.ID : (int?)null)
				.Select(g => new { PersonID = g.Key, Ids = JoinIds(g.Select(p => p.ID)) })
				.OrderBy(r => r.PersonID);

			query
				.ToList()
				.Select(r => new { r.Key, Ids = JoinIds(r.Items.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key)
				.ShouldBe(expected);

			entityKey
				.ToList()
				.Select(r => new { r.PersonID, Ids = JoinIds(r.Items.Select(p => p.ID)) })
				.OrderBy(r => r.PersonID)
				.ShouldBe(expectedByPatient);
		}

		// The items are found by the whole key, as the aggregates are (GroupKeyFindsItsRowsByItsWholeValue). The builder writes
		// that correlation, so SQLite is enough.
		[Test]
		public void GroupKeyLoadsItsItemsByItsWholeValue(
			[IncludeDataSources(TestProvName.AllSQLite)] string               context,
			[Values]                                     CompareNulls         compareNulls,
			[Values]                                     EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseGuardGrouping(false));

			var projected = db.Child
				.Select(c => new { c.ParentID, Sub = new { c.ChildID } });

			var partlyAssigned = db.Child
				.Select(c => new ChildKeyProjection { ParentID = c.ParentID });

			var nestedElement =
				from x in projected
				group x by x into g
				select new
				{
					g.Key.ParentID,
					g.Key.Sub.ChildID,
					Items = g.ToList(),
				};

			var nestedInCte =
				from x in projected.AsCte()
				group x by x into g
				select new
				{
					g.Key.ParentID,
					g.Key.Sub.ChildID,
					Items = g.ToList(),
				};

			var partlyAssignedElement =
				from x in partlyAssigned
				group x by x into g
				select new
				{
					g.Key.ParentID,
					Items = g.ToList(),
				};

			var partlyAssignedInCte =
				from x in partlyAssigned.AsCte()
				group x by x into g
				select new
				{
					g.Key.ParentID,
					Items = g.ToList(),
				};

			var keyedEntity =
				from p in db.Patient
				group p by p.Person into g
				select new
				{
					g.Key.ID,
					Items = g.ToList(),
				};

			// A row of a table reached through a join, not an association: Parent has no primary key, so every column.
			var joinedEntity =
				from c in db.Child
				join p in db.Parent on c.ParentID equals p.ParentID
				group c by p into g
				select new
				{
					g.Key.ParentID,
					Items = g.ToList(),
				};

			// The second side returns the primary keys of the first, with another name.
			var concatenated =
				from p in db.Person
					.Concat(db.Person.Select(p => new Person { ID = p.ID, FirstName = "Other", LastName = p.LastName, MiddleName = p.MiddleName, Gender = p.Gender }))
				group p by p into g
				select new
				{
					g.Key.ID,
					g.Key.FirstName,
					Items = g.ToList(),
				};

			var expectedByChild = Child
				.Select(c => new { c.ParentID, c.ChildID, Ids = JoinIds([c.ChildID]) })
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID);

			// The items carry the only member the projection assigns.
			var expectedByParentID = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { ParentID = g.Key, Ids = JoinIds(g.Select(c => c.ParentID)) })
				.OrderBy(r => r.ParentID);

			var expectedByParent = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { ParentID = g.Key, Ids = JoinIds(g.Select(c => c.ChildID)) })
				.OrderBy(r => r.ParentID);

			var expectedByPerson = Patient
				.Select(p => new { ID = p.PersonID, Ids = JoinIds([p.PersonID]) })
				.OrderBy(r => r.ID);

			var expectedConcatenated = Person
				.SelectMany(p => new[] { p.FirstName, "Other" }, (p, name) => new { p.ID, FirstName = name, Names = name })
				.OrderBy(r => r.ID)
				.ThenBy(r => r.FirstName);

			nestedElement
				.ToList()
				.Select(r => new { r.ParentID, r.ChildID, Ids = JoinIds(r.Items.Select(x => x.Sub.ChildID)) })
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedByChild);

			nestedInCte
				.ToList()
				.Select(r => new { r.ParentID, r.ChildID, Ids = JoinIds(r.Items.Select(x => x.Sub.ChildID)) })
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ShouldBe(expectedByChild);

			partlyAssignedElement
				.ToList()
				.Select(r => new { r.ParentID, Ids = JoinIds(r.Items.Select(x => x.ParentID)) })
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParentID);

			partlyAssignedInCte
				.ToList()
				.Select(r => new { r.ParentID, Ids = JoinIds(r.Items.Select(x => x.ParentID)) })
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParentID);

			keyedEntity
				.ToList()
				.Select(r => new { r.ID, Ids = JoinIds(r.Items.Select(p => p.PersonID)) })
				.OrderBy(r => r.ID)
				.ShouldBe(expectedByPerson);

			joinedEntity
				.ToList()
				.Select(r => new { r.ParentID, Ids = JoinIds(r.Items.Select(c => c.ChildID)) })
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedByParent);

			concatenated
				.ToList()
				.Select(r => new { r.ID, r.FirstName, Names = string.Join(",", r.Items.Select(p => p.FirstName)) })
				.OrderBy(r => r.ID)
				.ThenBy(r => r.FirstName)
				.ShouldBe(expectedConcatenated);
		}

		// The root of a hierarchy without a primary key is compared by the columns of its derived types too. The builder writes
		// that correlation, so SQLite is enough.
		[Test]
		public void KeylessInheritanceRootKeyLoadsItsItems(
			[IncludeDataSources(TestProvName.AllSQLite)] string               context,
			[Values]                                     CompareNulls         compareNulls,
			[Values]                                     EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseGuardGrouping(false));

			using var table = db.CreateLocalTable<KeylessBase>();

			db.Insert(new KeylessBase { Kind = 1, Name = "base" });
			db.Insert(new KeylessBase { Kind = 1, Name = "base" });
			db.Insert(new KeylessBase { Kind = 1, Name = null });
			db.Insert(new KeylessDerived { Kind = 2, Name = "derived", Extra = 7 });
			db.Insert(new KeylessDerived { Kind = 2, Name = "derived", Extra = 8 });
			db.Insert(new KeylessDerived { Kind = 2, Name = "derived", Extra = null });

			var query =
				from x in table
				group x by x into g
				select new
				{
					g.Key.Name,
					((KeylessDerived)g.Key).Extra,
					Items = g.ToList(),
				};

			query
				.ToList()
				.OrderBy(r => r.Name)
				.ThenBy(r => r.Extra)
				.Select(r => $"{r.Name}:{r.Extra} = {string.Join(",", r.Items.Select(x => $"{x.Name}:{(x as KeylessDerived)?.Extra}"))}")
				.ShouldBe(
				[
					": = :",
					"base: = base:,base:",
					"derived: = derived:",
					"derived:7 = derived:7",
					"derived:8 = derived:8",
				]);
		}

		// The rows of a NULL key are found by `=` with two IS NULL beside it, which ClickHouse takes in a subquery.
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void AnyAndAllReadTheRowsOfANullKeyGroup([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var query =
				from p in db.Parent
				group p by p.Value1 into g
				select new
				{
					g.Key,
					Any = g.Any(p => p.ParentID > 1),
					All = g.All(p => p.ParentID > 1),
				};

			AssertQuery(query);
		}

		// The first row is read by a join on a row number where the provider has no LATERAL, by `=` with two IS NULL beside it too.
		[Test]
		[ThrowsRequiredOuterJoins(TestProvName.AllNativeAccess, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3, TestProvName.AllSybase)]
		public void FirstReadsTheFirstRowOfANullKeyGroup([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseGuardGrouping(false));

			var query =
				from p in db.Parent
				group p by p.Value1 into g
				select new
				{
					g.Key,
					First = g
						.OrderBy(p => p.ParentID)
						.First(),
				};

			AssertQuery(query);
		}

		// The loaded items don't need the column that tells a missing group. It would keep the grouping's query from becoming a
		// SELECT DISTINCT, and SQL Server CE reads another group's rows beside the GROUP BY form (#6752).
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void AnyBesideTheItemsOfAGroup([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseGuardGrouping(false));

			var query =
				from p in db.Parent
				group p by p.Value1 into g
				select new
				{
					g.Key,
					Any   = g.Any(p => p.ParentID > 5),
					Items = g.ToList(),
				};

			var expected = Parent
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Any = g.Any(p => p.ParentID > 5), Ids = JoinIds(g.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key);

			query
				.ToList()
				.Select(r => new { r.Key, r.Any, Ids = JoinIds(r.Items.Select(p => p.ParentID)) })
				.OrderBy(r => r.Key)
				.ShouldBe(expected);
		}

		// A key that cannot be NULL is compared by `=` alone, which the keyed strategy writes as IN.
		[Test]
		public void KeyedQueryLoadsTheItemsOfANotNullKey([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery)
				.UseGuardGrouping(false));

			var query =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Items = g.ToList(),
				};

			var expected = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Ids = JoinIds(g.Select(c => c.ChildID)) })
				.OrderBy(r => r.Key);

			query
				.ToList()
				.Select(r => new { r.Key, Ids = JoinIds(r.Items.Select(c => c.ChildID)) })
				.OrderBy(r => r.Key)
				.ShouldBe(expected);
		}

		// A subquery over the group finds the rows of a NULL key too. The builder writes that correlation, so SQLite is enough.
		[Test]
		public void NullKeyGroupInASubqueryReadsItsRows([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var query =
				from p in db.Parent
				group p by p.Value1 into g
				select new
				{
					g.Key,
					Any   = g.Any(p => p.ParentID > 1),
					All   = g.All(p => p.ParentID > 1),
					Taken = g
						.Take(5)
						.Count(),
				};

			AssertQuery(query);
		}

		// An input over the grouping's own rows and key keeps the aggregate in the grouping's query. The builder decides
		// that, so SQLite is enough.
		[Test]
		public void AggregateOverTheGroupReadsTheTableOnce([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Count = g.Count(c => c.ChildID > g.Key * 10),
				};

			AssertQuery(query);

			query
				.CountTables()
				.ShouldBe(1);
		}

		// A grouping correlated to a joined source, before or after `GroupBy`, can read it in its aggregates too, so they stay
		// in the grouping's query. The builder decides it, so two providers with a lateral join are enough: SQLite has none,
		// and SQL Server refuses an outer reference beside another column in an aggregate.
		[Test]
		public void CorrelatedGroupAggregateReadsTheTableOnce([IncludeDataSources(TestProvName.AllPostgreSQL93Plus, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from g in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => c.ParentID)
				select new
				{
					p.ParentID,
					Sum = g.Sum(c => c.ChildID * p.ParentID),
				};

			var correlatedAfter =
				from p in db.Parent
				from g in db.Child
					.GroupBy(c => c.ParentID)
					.Where(g => g.Key == p.ParentID)
				select new
				{
					p.ParentID,
					Sum = g.Sum(c => c.ChildID * p.ParentID),
				};

			AssertQuery(query);
			AssertQuery(correlatedAfter);

			query
				.CountTables()
				.ShouldBe(2);

			correlatedAfter
				.CountTables()
				.ShouldBe(2);
		}

		// On the optional side of an outer join a missing group reads NULL in every aggregate. One the grouping's query cannot
		// compute, here over another aggregate of the group, is read in a subquery by the group's key, which is NULL for a missing
		// group and finds the rows of the group keyed by NULL. Native Access does not NULL-extend a constant, which is how the
		// other providers tell a missing group.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6746, Configuration = ProviderName.InformixDB2, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "ParentID = 2, Count = 0, Above = -2147483648",
			Details = "Informix reads the COUNT of a missing group as 0, and a CASE over a COUNT subquery as int.MinValue.")]
		public void OptionalGroupAggregateReadsNullForAMissingGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = (int?)g.Count(),
					Above = (int?)g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			// The ordering puts a subquery between, which reads the grouping through a member.
			var ordered =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Count = (int?)g.Count(),
					Above = (int?)g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			// Read as an int, a missing group is 0, as the count beside it is.
			var notNullable =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = g.Count(),
					Above = g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			// Written out: AssertQuery's in-memory side reads 0, not NULL, for a missing group.
			var expected =
				from p in Parent
				let items = Parent
					.Where(x => x.Value1 == p.ParentID)
					.ToList()
				select new
				{
					p.ParentID,
					Count = items.Count == 0 ? (int?)null : items.Count,
					Above = items.Count == 0 ? (int?)null : items.Count(x => x.ParentID >= items.Average(y => y.ParentID)),
				};

			var expectedNotNullable =
				from p in Parent
				let items = Parent
					.Where(x => x.Value1 == p.ParentID)
					.ToList()
				select new
				{
					p.ParentID,
					Count = items.Count,
					Above = items.Count(x => x.ParentID >= items.Average(y => y.ParentID)),
				};

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected.OrderBy(r => r.ParentID));

			ordered
				.ToList()
				.ShouldBe(expected.OrderBy(r => r.ParentID));

			notNullable
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedNotNullable.OrderBy(r => r.ParentID));
		}

		// The same for aggregates over a row outside the grouping. Providers with a lateral join compute them in the grouping's
		// query, the others read them in the subquery. SQL Server, SQL CE and ASE refuse such an aggregate wherever it is, SAP HANA in
		// a lateral join.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "Aggregates on the right side of an APPLY cannot reference columns from the left side")]
		[ThrowsForProvider("System.Data.SqlClient.SqlException", TestProvName.AllSqlServerSystem, ErrorMessage = "Multiple columns are specified in an aggregated expression containing an outer reference")]
		[ThrowsForProvider("Microsoft.Data.SqlClient.SqlException", TestProvName.AllSqlServerMS, ErrorMessage = "Multiple columns are specified in an aggregated expression containing an outer reference")]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "Cannot perform an aggregate function on a column from a table not declared in the same subquery")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "correlated projection in LATERAL")]
		[ActiveIssue(6746, Configuration = ProviderName.InformixDB2, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "ParentID = 2, Count = 0, Sum = ",
			Details = "Informix reads the COUNT of a missing group as 0.")]
		public void OptionalGroupAggregateOverTheOuterRowReadsNullForAMissingGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = (int?)g.Count(),
					Sum   = (int?)g.Sum(x => x.ParentID + p.ParentID),
				};

			// The ordering puts a subquery between, which reads the grouping through a member.
			var ordered =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Count = (int?)g.Count(),
					Sum   = (int?)g.Sum(x => x.ParentID + p.ParentID),
				};

			var otherAggregates =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Min     = (int?)g.Min(x => x.ParentID + p.ParentID),
					Max     = (int?)g.Max(x => x.ParentID + p.ParentID),
					Average = (double?)g.Average(x => x.ParentID + p.ParentID),
				};

			// Read as an int, a missing group is 0, as the count beside it is.
			var notNullable =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = g.Count(),
					Sum   = g.Sum(x => x.ParentID + p.ParentID),
				};

			// Written out: AssertQuery's in-memory side reads 0, not NULL, for a missing group.
			var expected =
				from p in Parent
				let items = Parent
					.Where(x => x.Value1 == p.ParentID)
					.ToList()
				select new
				{
					p.ParentID,
					Count = items.Count == 0 ? (int?)null : items.Count,
					Sum   = items.Count == 0 ? (int?)null : items.Sum(x => x.ParentID + p.ParentID),
				};

			var expectedOtherAggregates =
				from p in Parent
				let items = Parent
					.Where(x => x.Value1 == p.ParentID)
					.ToList()
				select new
				{
					p.ParentID,
					Min     = items.Count == 0 ? (int?)null    : items.Min(x => x.ParentID + p.ParentID),
					Max     = items.Count == 0 ? (int?)null    : items.Max(x => x.ParentID + p.ParentID),
					Average = items.Count == 0 ? (double?)null : items.Average(x => x.ParentID + p.ParentID),
				};

			var expectedNotNullable =
				from p in Parent
				let items = Parent
					.Where(x => x.Value1 == p.ParentID)
					.ToList()
				select new
				{
					p.ParentID,
					Count = items.Count,
					Sum   = items.Sum(x => x.ParentID + p.ParentID),
				};

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected.OrderBy(r => r.ParentID));

			ordered
				.ToList()
				.ShouldBe(expected.OrderBy(r => r.ParentID));

			otherAggregates
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedOtherAggregates.OrderBy(r => r.ParentID));

			notNullable
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expectedNotNullable.OrderBy(r => r.ParentID));
		}

		// A group keyed by NULL is there: its aggregates read its rows, though its key reads NULL as a missing group's does. The
		// ordering puts a subquery between, which reads the grouping through a member.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void OptionalGroupKeyedByNullReadsItsRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.Value1)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = (int?)g.Count(),
					Above = (int?)g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			var ordered =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.Value1)
					.DefaultIfEmpty()
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Count = (int?)g.Count(),
					Above = (int?)g.Count(x => x.ParentID >= g.Average(y => y.ParentID)),
				};

			AssertQuery(query);
			AssertQuery(ordered);
		}

		// The grouping is optional inside a query that is optional itself: a group either join did not find reads NULL. The builder
		// decides that, so SQLite is enough, with two providers that could correlate the grouping by a lateral join.
		[Test]
		public void OptionalGroupAggregateThroughTwoOuterJoins([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL93Plus, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var direct =
				from q in db.Parent.Where(q => q.ParentID == 1)
				from r in
				(
					from p in db.Parent
					from g in db.Parent
						.GroupBy(x => x.Value1)
						.Where(g => g.Key == p.ParentID)
						.DefaultIfEmpty()
					select g
				)
				.DefaultIfEmpty()
				select (int?)r.Count(x => x.ParentID >= r.Average(y => y.ParentID));

			var throughMember =
				from q in db.Parent.Where(q => q.ParentID == 1)
				from r in
				(
					from p in db.Parent
					from g in db.Parent
						.GroupBy(x => x.Value1)
						.Where(g => g.Key == p.ParentID)
						.DefaultIfEmpty()
					select new { p.ParentID, Group = g }
				)
				.DefaultIfEmpty()
				select new
				{
					r.ParentID,
					Above = (int?)r.Group.Count(x => x.ParentID >= r.Group.Average(y => y.ParentID)),
				};

			// Written out: AssertQuery's in-memory side reads 0, not NULL, for a missing group.
			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Items = Parent
						.Where(x => x.Value1 == p.ParentID)
						.ToList(),
				})
				.Select(r => new { r.ParentID, Above = r.Items.Count == 0 ? (int?)null : r.Items.Count(x => x.ParentID >= r.Items.Average(y => y.ParentID)) })
				.OrderBy(r => r.ParentID)
				.ToList();

			direct
				.ToList()
				.OrderBy(v => v)
				.ShouldBe(expected.Select(r => r.Above).OrderBy(v => v));

			throughMember
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// A missing group has no rows, though its key reads NULL as that of the group keyed by NULL does. The ordering puts a
		// subquery between, which reads the grouping through a member.
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void SubqueryOverAMissingGroupHasNoRows([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var query =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Any = g.Any(x => x.ParentID > 0),
					All = g.All(x => x.ParentID > 100),
				};

			var ordered =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Any = g.Any(x => x.ParentID > 0),
					All = g.All(x => x.ParentID > 100),
				};

			var filtered =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				where g.Any(x => x.ParentID > 0)
				select p.ParentID;

			// Written out: AssertQuery's in-memory side has no group to read.
			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Any = Parent.Any(x => x.Value1 == p.ParentID),
					All = !Parent.Any(x => x.Value1 == p.ParentID),
				})
				.OrderBy(r => r.ParentID)
				.ToList();

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);

			ordered
				.ToList()
				.ShouldBe(expected);

			filtered
				.ToList()
				.OrderBy(id => id)
				.ShouldBe(expected.Where(r => r.Any).Select(r => r.ParentID));
		}

		// One more query between: without LATERAL or a window function its columns are read by subqueries, the key and the one that
		// tells a missing group among them. Oracle 12 and later can read a constant of an outer-joined query as NULL below an APPLY
		// with a row limit, by their choice of the plan: 12 and 18 do for the persons, 23 for the parents.
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsRequiredOuterJoins(TestProvName.AllSybase)]
		public void MissingGroupOfALimitedQueryHasNoRows([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var persons =
				from p in db.Person
				from q in
				(
					from x in db.Person
					from g in db.Parent
						.GroupBy(y => y.Value1)
						.Where(g => g.Key == x.ID)
						.DefaultIfEmpty()
					select new { x.ID, Group = g }
				)
				.Where(q => q.ID == p.ID)
				.Take(1)
				.DefaultIfEmpty()
				select new
				{
					p.ID,
					Any = q.Group.Any(x => x.ParentID > 0),
				};

			var parents =
				from p in db.Parent
				from q in
				(
					from x in db.Parent
					from g in db.Parent
						.GroupBy(y => y.Value1)
						.Where(g => g.Key == x.ParentID)
						.DefaultIfEmpty()
					select new { x.ParentID, Group = g }
				)
				.Where(q => q.ParentID == p.ParentID)
				.Take(1)
				.DefaultIfEmpty()
				select new
				{
					ID  = p.ParentID,
					Any = q.Group.Any(x => x.ParentID > 0),
				};

			var expectedPersons = Person
				.Select(p => new { p.ID, Any = Parent.Any(x => x.Value1 == p.ID) })
				.OrderBy(r => r.ID);

			var expectedParents = Parent
				.Select(p => new { ID = p.ParentID, Any = Parent.Any(x => x.Value1 == p.ParentID) })
				.OrderBy(r => r.ID);

			persons
				.ToList()
				.OrderBy(r => r.ID)
				.ShouldBe(expectedPersons);

			parents
				.ToList()
				.OrderBy(r => r.ID)
				.ShouldBe(expectedParents);
		}

		// The same for items loaded from a missing group.
		[Test]
		public void MissingGroupLoadsNoItems([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			CheckItemsOfMissingGroup(db);
		}

		// The other strategies read the group through a CTE or by its keys. The builder writes both, so SQLite is enough. The keyed
		// one takes only the limited query and loads the other as the default strategy does.
		[Test]
		public void MissingGroupLoadsNoItemsByOtherStrategies(
			[IncludeDataSources(TestProvName.AllSQLite)]                             string               context,
			[Values(CompareNulls.LikeClr, CompareNulls.LikeSql)]                     CompareNulls         compareNulls,
			[Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o
				.UseCompareNulls(compareNulls)
				.UseDefaultEagerLoadingStrategy(strategy));

			CheckItemsOfMissingGroup(db);

			var limited =
				from p in db.Parent
				from q in
				(
					from x in db.Parent
					from g in db.Parent
						.GroupBy(y => y.Value1)
						.Where(g => g.Key == x.ParentID)
						.DefaultIfEmpty()
					select new { x.ParentID, Group = g }
				)
				.Where(q => q.ParentID == p.ParentID)
				.Take(1)
				.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Items = q.Group
						.Where(x => x.ParentID > 0)
						.ToList(),
				};

			var expected = Parent
				.Select(p => new { p.ParentID, Ids = JoinIds(Parent.Where(x => x.Value1 == p.ParentID).Select(x => x.ParentID)) })
				.OrderBy(r => r.ParentID);

			limited
				.ToList()
				.Select(r => new { r.ParentID, Ids = JoinIds(r.Items.Select(x => x.ParentID)) })
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// A set operation takes no column after its branches are built, so the one that tells a missing group is among them from
		// the start. The builder decides it, so SQLite is enough.
		[Test]
		public void MissingGroupInASetOperationHasNoRows(
			[IncludeDataSources(TestProvName.AllSQLite)]         string       context,
			[Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var branch =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Later = db.Parent
						.Where(d => g.Count(x => x.ParentID < d.ParentID) > 0)
						.Select(d => d.ParentID)
						.ToList(),
				};

			var expected = Parent
				.Concat(Parent)
				.Select(p => new
				{
					p.ParentID,
					Later = JoinIds(Parent
						.Where(d => Parent.Any(x => x.Value1 == p.ParentID && x.ParentID < d.ParentID))
						.Select(d => d.ParentID)),
				})
				.OrderBy(r => r.ParentID);

			branch
				.Concat(branch)
				.ToList()
				.Select(r => new { r.ParentID, Later = JoinIds(r.Later) })
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		void CheckItemsOfMissingGroup(ITestDataContext db)
		{
			var query =
				from p in db.Parent
				from g in db.Parent
					.GroupBy(x => x.Value1)
					.Where(g => g.Key == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Items = g
						.Where(x => x.ParentID > 0)
						.ToList(),
				};

			var expected = Parent
				.Select(p => new { p.ParentID, Ids = JoinIds(Parent.Where(x => x.Value1 == p.ParentID).Select(x => x.ParentID)) })
				.OrderBy(r => r.ParentID);

			query
				.ToList()
				.Select(r => new { r.ParentID, Ids = JoinIds(r.Items.Select(x => x.ParentID)) })
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// A part of the key that is a condition is compared with NULL as a condition, which has no value to compare on some
		// providers. SQLite reads the aggregate in a subquery, the others in the lateral join.
		[Test]
		public void OptionalGroupKeyedByConditionReadsItsRows(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL93Plus, TestProvName.AllDuckDB)] string       context,
			[Values]                                                                                               CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var query =
				from p in db.Parent
				from g in db.Child
					.GroupBy(c => new { c.ParentID, Big = c.ChildID > 21 })
					.Where(g => g.Key.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = (int?)g.Count(),
					Sum   = (int?)g.Sum(c => c.ChildID + p.ParentID),
				};

			// Written out: AssertQuery's in-memory side reads 0, not NULL, for a missing group.
			var expected =
				from p in Parent
				from g in Child
					.GroupBy(c => new { c.ParentID, Big = c.ChildID > 21 })
					.Where(g => g.Key.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Count = g?.Count(),
					Sum   = g?.Sum(c => c.ChildID + p.ParentID),
				};

			query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.Sum)
				.ShouldBe(expected.OrderBy(r => r.ParentID).ThenBy(r => r.Sum));
		}

		[Table]
		sealed class GroupedTask
		{
			[Column(IsPrimaryKey = true)]
			public int Id { get; set; }

			[Association(ExpressionPredicate = nameof(ActualStageExp))]
			public GroupedTaskStage? ActualStage { get; set; }

			private static Expression<Func<GroupedTask, GroupedTaskStage, bool>> ActualStageExp()
				=> (t, ts) => t.Id == ts.TaskId && ts.Actual == true;
		}

		[Table]
		sealed class GroupedTaskStage
		{
			[Column(IsPrimaryKey = true)]
			public int Id { get; set; }

			[Column]
			public int TaskId { get; set; }

			[Column]
			[Column(Configuration = ProviderName.DB2, DbType = "char")]
			public bool Actual { get; set; }
		}

		private sealed class GroupByWrapper
		{
			public GroupByWrapper()
			{
			}

			public LastInChain GroupByContainer { get; set; } = null!;
		}

		private sealed class LastInChain
		{
			public LastInChain()
			{
			}

			public string  Name  { get; set; } = null!;
			public object? Value { get; set; }
		}

		private sealed class AggregationWrapper
		{
			public AggregationWrapper()
			{
			}

			public LastInChain GroupByContainer { get; set; } = null!;
			public LastInChain Container        { get; set; } = null!;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1225")]
		public void GroupByWrapperKeyWithAssociationSum([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable<GroupedTask>();
			using var ts = db.CreateLocalTable<GroupedTaskStage>();
			db.Insert(new GroupedTask { Id = 1 }, t.TableName);
			db.Insert(new GroupedTask { Id = 2 }, t.TableName);
			db.Insert(new GroupedTaskStage { Id = 2, TaskId = 1, Actual = true }, ts.TableName);

			var query = t
							.GroupBy(it => new GroupByWrapper()
							{
								GroupByContainer = new LastInChain()
								{
									Name = "Id",
									Value = it.Id
								}
							})
							.Select(it => new AggregationWrapper()
							{
								GroupByContainer = it.Key.GroupByContainer,
								Container = new LastInChain()
								{
									Name = "TotalId",
									Value = it
										.AsQueryable()
										.Sum(_ => (_.ActualStage == null)? null: (int?)_.ActualStage.Id)
								}
							});
			var res = query.AsEnumerable().OrderBy(_ => _.GroupByContainer.Value).ToArray();

			Assert.That(res, Has.Length.EqualTo(2));
			Assert.That(res[0].Container, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Container.Value, Is.EqualTo(2));
				Assert.That(res[1].Container, Is.Not.Null);
			}

			Assert.That(res[1].Container.Value, Is.Null);
		}

		[Sql.Expression("COUNT(*) * 100E0 / SUM(COUNT(*)) OVER()", ServerSideOnly = true, IsAggregate = true)]
		private static double GroupedCountPercents()
		{
			throw new ServerSideOnlyException(nameof(GroupedCountPercents));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/133")]
		public void WindowExpressionOverGroupByWithWhere([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);
			var result = db.Child
					.GroupBy(_ => _.ParentID)
					.Select(_ => new { CountPercents = GroupedCountPercents(), Sum = _.Sum(r => r.ParentID) })
					.Where(_ => _.Sum != 36)
					.ToList();

			Assert.That(result, Has.Count.EqualTo(5));

			Assert.That(result.Sum(_ => _.CountPercents), Is.EqualTo(100d).Within(0.001));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/133")] // LinqService fails with decimals
		public void WindowExpressionOverGroupByWithHaving([SupportsAnalyticFunctionsContext(false)] string context)
		{
			using var db = GetDataContext(context);
			var result = db.Child
					.GroupBy(_ => _.ParentID)
					.Select(_ => new { CountPercents = GroupedCountPercents(), Sum = _.Sum(r => r.ParentID) })
					.Having(_ => _.Sum != 36)
					.ToList();

			Assert.That(result, Has.Count.EqualTo(5));
			Assert.That(result.Sum(_ => _.CountPercents), Is.EqualTo(100d).Within(0.001));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/133"), ActiveIssue(133, ErrorMessage = "Expected: 100.0d +/- 0.001d",
			Details = "The percentages sum to 65 rather than 100 because the window runs over the filtered rows. Declared on the constraint's own text rather than the caller expression NUnit prints above it, which is not stable across environments. Same number on SQLite, SQL Server and PostgreSQL, direct and remote.")]
		public void WindowFunctionExtensionOverGroupByWithWhere([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);
			var result = db.Child
					.GroupBy(_ => _.ParentID)
					.Select(_ => new
					{
						CountPercents = _.Count() * 100d / Sql.Ext.Sum(_.Count()).Over().ToValue(),
						Sum = _.Sum(r => r.ParentID)
					})
					.Where(_ => _.Sum != 36)
					.ToList();

			Assert.That(result, Has.Count.EqualTo(5));
			Assert.That(result.Sum(_ => _.CountPercents), Is.EqualTo(100d).Within(0.001));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/133")]
		public void WindowFunctionExtensionOverGroupByWithHaving([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);
			var result = db.Child
					.GroupBy(c => c.ParentID)
					.Select(g => new
					{
						CountPercents = g.Count() * 100d / Sql.Ext.Sum(g.Count()).Over().ToValue(),
						Sum = g.Sum(r => r.ParentID)
					})
					.Having(x => x.Sum != 36)
					.ToList();

			Assert.That(result, Has.Count.EqualTo(5));
			Assert.That(result.Sum(_ => _.CountPercents), Is.EqualTo(100d).Within(0.001));
		}

		public enum GroupedResourceStatus
		{
			Undefined = 0,
			Used = 40,
			Finished = 88
		}

		[Table]
		public class GroupedResourceRecord
		{
			[Column]
			public Guid Id { get; set; }

			[Column(DataType = DataType.Int32)]
			public GroupedResourceStatus Status { get; set; }

			[Column]
			public Guid ResourceID { get; set; }

			[Column]
			public DateTime? ModifiedTimeStamp { get; set; }
		}

		[Table]
		public class GroupedLoadCarrier
		{
			[Column]
			public Guid Id { get; set; }

			[Column]
			public string? ResourceLabel { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2375")]
		public void GroupByJoinedColumnsWithHavingCount([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			using var itb = db.CreateLocalTable<GroupedResourceRecord>();
			using var lctb = db.CreateLocalTable<GroupedLoadCarrier>();
			var res = new GroupedLoadCarrier { Id = TestData.Guid1, ResourceLabel = "b" };
			db.Insert(res);
			var dto1 = new GroupedResourceRecord
			{
				ResourceID        = res.Id,
				Status            = GroupedResourceStatus.Used,
				ModifiedTimeStamp = TestData.DateTime - TimeSpan.FromHours(2),
				Id                = TestData.Guid2
			};
			db.Insert(dto1);
			var dto2 = new GroupedResourceRecord
			{
				ResourceID        = res.Id,
				Status            = GroupedResourceStatus.Used,
				ModifiedTimeStamp = TestData.DateTime- TimeSpan.FromHours(2),
				Id                = TestData.Guid3
			};
			db.Insert(dto2);

			var qry = from inventory in itb
					  join lc in lctb on inventory.ResourceID equals lc.Id
					  group inventory by new
					  {
						  inventory.Status,
						  lc.ResourceLabel
					  }
							into grp
					  where grp.Count() > 1
					  select grp;

			var groups = new List<KeyValuePair<string,IEnumerable<GroupedResourceRecord>>>();

			foreach (var group in qry)
			{
				groups.Add(new KeyValuePair<string, IEnumerable<GroupedResourceRecord>>(group.Key.ResourceLabel, group.OrderBy(x => x.ModifiedTimeStamp).ToList()));
			}

			var sql = ((DataConnection)db).LastQuery;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2478")]
		public void CrossApplyGroupedSubquery([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from p in db.GetTable<Parent>()
					from c in (from t in db.GetTable<Child>()
							   where t.ParentID == p.ParentID
							   group t by 1
						into g
							   select new { Count = g.Count(), Sum = g.Sum(_ => _.ChildID) })
					select new { p.ParentID, Count = c == null ? 0 : c.Count, Sum = c == null ? 0 : c.Sum };

			var result = query.ToArray();
			var cnt    = query.Count();

			Assert.That(cnt, Is.EqualTo(result.Length));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2478")]
		public void CrossApplyGroupedSubqueryWithParameterFilter([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values] bool shouldFilter, [Values] bool isPositive)
		{
			using var db = GetDataContext(context);
			var query =
					from p in db.GetTable<Parent>()
					from c in (from t in db.GetTable<Child>()
							   where t.ParentID == p.ParentID
							   group t by 1
						into g
							   select new { Count = g.Count(), Sum = g.Sum(_ => _.ChildID) })
					select new { p.ParentID, Count = c.Count, Sum = c.Sum };

			query = query.Where(q => shouldFilter ? q.Count > 0 : isPositive);

			var result = query.ToArray();
			var cnt    = query.Count();

			Assert.That(cnt, Is.EqualTo(result.Length));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2478")]
		public void CrossApplyAggregateExtensionSubquery([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from p in db.GetTable<Parent>()
					from c in (from t in db.GetTable<Child>()
							   where t.ParentID == p.ParentID
							   select new { Count = Sql.Ext.Count().ToValue(), Sum = Sql.Ext.Sum(t.ChildID).ToValue() })
					select new { p.ParentID, Count = c == null ? 0 : c.Count, Sum = c == null ? 0 : c.Sum };

			var result = query.ToArray();
			var cnt    = query.Count();

			Assert.That(cnt, Is.EqualTo(result.Length));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2478")]
		public void CrossApplyGroupedSubqueryWithInequalityCorrelation([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from p in db.GetTable<Parent>()
					// where p.ParentID <= 2
					from c in (from t in db.GetTable<Child>()
							   where t.ParentID != p.ParentID && p.ParentID <= 2
							   group t by 1
						into g
							   select new { Count = g.Count(), Sum = g.Sum(_ => _.ChildID) })
					select new { p.ParentID, Count = c == null ? 0 : c.Count, Sum = c == null ? 0 : c.Sum };

			var result = query.ToArray();
			var cnt    = query.Count();

			Assert.That(cnt, Is.EqualTo(result.Length));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2478")]
		public void OuterApplyGroupedSubquery([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from p in db.GetTable<Parent>()
					from c in (from t in db.GetTable<Child>()
							   where t.ParentID == p.ParentID
							   group t by 1
						into g
							   select new { Count = g.Count() }).DefaultIfEmpty()
					select new { p.ParentID, Count = c == null ? 0 : c.Count };

			var result = query.ToArray();
			var cnt    = query.Count();

			Assert.That(cnt, Is.EqualTo(result.Length));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2478")]
		public void GroupedSubqueryAnyRemovesExists([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from p in db.GetTable<Parent>()
					where (from t in db.GetTable<Child>()
						   where t.ParentID == p.ParentID
						   group t by 1
						into g
						   select new { Count = g.Count(), Sum = g.Sum(_ => _.ChildID) }).Any()
					select p;

			var result = query.ToArray();
			var cnt    = query.Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(query.ToSqlQuery().Sql, Does.Not.Contain("EXISTS"));

				Assert.That(cnt, Is.EqualTo(result.Length));
			}
		}

		sealed class GroupedMessageLog
		{
			public long Id { get; set; }
			public DateTime TimestampGenerated { get; set; }
			public DateTime? TimestampGone { get; set; }
			public string? MessageClassName { get; set; }
			public string? ExternID1 { get; set; }
			public string? TranslatedMessageGroup { get; set; }
			public string? TranslatedMessage1 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2564")]
		public void GroupByHourWithMinTrimAndDurationSum([IncludeDataSources(TestProvName.AllOracle, TestProvName.AllClickHouse)] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<GroupedMessageLog>()
				.HasTableName("GroupedMessageLog")
				.Property(e => e.Id).IsPrimaryKey()
				.Build();

			using var db = GetDataContext(context, ms);
			db.DropTable<GroupedMessageLog>(throwExceptionIfNotExists: false);
			db.CreateTable<GroupedMessageLog>();
			{
				var from = TestData.DateTime.AddDays(-1);
				var to   = TestData.DateTime;

				var qry = (from m in db.GetTable<GroupedMessageLog>()
						   where m.TimestampGone.HasValue &&
								 m.TimestampGenerated >= @from &&
								 m.TimestampGenerated <= to &&
								 m.MessageClassName == "Error"
						   group m by new { m.ExternID1, m.TranslatedMessageGroup, m.TimestampGenerated.Hour } into tgGroup
						   select new
						   {
							   MessageText       = tgGroup.Min(x => x.TranslatedMessage1)!.Trim(),
							   GroupName         = tgGroup.Key.TranslatedMessageGroup,
							   Hour              = tgGroup.Key.Hour,
							   Count             = tgGroup.Count(),
							   DurationInSeconds = (long)tgGroup.Sum(x => (x.TimestampGone!.Value - x.TimestampGenerated).TotalMilliseconds),
						   });

				var data = qry.ToList();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/241")]
		public void GroupByEntityAfterContainsFilter([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(new DataOptions().UseConfiguration(context).UseGuardGrouping(false));
			var jj  = from o in db.Customer select o;
			jj = jj.Where(x => x.CompanyName.Contains("t"));
			var t1g = jj.GroupBy(_ => _).ToDictionary(_ => _.Key, _ => _.ToList());

			Assert.That(t1g, Is.Not.Empty);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/264")]
		public void GroupByTwoServerFunctionKeysSelectKey([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var actual = db.GetTable<LinqDataTypes>()
					.GroupBy(_ => new { month = ServerMonth(_.DateTimeValue), year = ServerYear(_.DateTimeValue) })
					.Select(_ => _.Key).ToList();

			var expected = Types
					.GroupBy(_ => new { month = ServerMonth(_.DateTimeValue), year = ServerYear(_.DateTimeValue) })
					.Select(_ => _.Key).ToList();

			AreEqual(expected, actual);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/264")]
		public void GroupByServerFunctionKeySelectKey([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var actual = db.GetTable<LinqDataTypes>()
					.GroupBy(_ => ServerMonth(_.DateTimeValue))
					.Select(_ => _.Key).ToList();

			var expected = Types
					.GroupBy(_ => ServerMonth(_.DateTimeValue))
					.Select(_ => _.Key).ToList();

			AreEqual(expected, actual);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/264")]
		public void GroupByTwoServerFunctionKeysCountAndSelectKeyParts([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var actualCount = db.GetTable<LinqDataTypes>()
					.GroupBy(_ => new { month = ServerMonth(_.DateTimeValue), year = ServerYear(_.DateTimeValue) })
					.Count();

			var expectedCount = Types
					.GroupBy(_ => new { month = ServerMonth(_.DateTimeValue), year = ServerYear(_.DateTimeValue) })
					.Count();

			Assert.That(actualCount, Is.EqualTo(expectedCount));

			var actual = db.GetTable<LinqDataTypes>()
					.GroupBy(_ => new { month = ServerMonth(_.DateTimeValue), year = ServerYear(_.DateTimeValue) })
					.Select(_ => new { _.Key.month, _.Key.year }).ToList();

			var expected = Types
					.GroupBy(_ => new { month = ServerMonth(_.DateTimeValue), year = ServerYear(_.DateTimeValue) })
					.Select(_ => new { _.Key.month, _.Key.year }).ToList();

			AreEqual(expected, actual);
		}

		[Sql.Expression("MONTH({0})", ServerSideOnly = true)]
		private static int ServerMonth(DateTime date)
		{
			return date.Month;
		}

		[Sql.Expression("YEAR({0})", ServerSideOnly = true)]
		private static int ServerYear(DateTime date)
		{
			return date.Year;
		}

		[Table(Name = "CountDistinctTest")]
		public class CountDistinctRow
		{
			[Column, PrimaryKey]
			public int ID { get; set; }

			[Column]
			public int GroupCol { get; set; }

			[Column]
			public int LinkCol { get; set; }

			[Column]
			public int? NotUsed { get; set; }

			public static CountDistinctRow[] MakeTestData()
			{
				return Enumerable.Range(0, 100)
					.Select(i => new CountDistinctRow { ID = i, GroupCol = i / 20, LinkCol = i % 5 })
					.ToArray();
			}
		}
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2662")]
		public void GroupPropertyValueAndDistinct([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var testData = CountDistinctRow.MakeTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var query =
					from row in table
					group row.LinkCol by row.GroupCol
					into grp
					select new {grp.Key, c1 = grp.Count(), c2 = grp.Distinct().Count()};

			var expected =
					from row in testData
					group row.LinkCol by row.GroupCol
					into grp
					select new {grp.Key, c1 = grp.Count(), c2 = grp.Distinct().Count()};

			Assert.That(query, Is.EqualTo(expected));
		}

		[Table]
		sealed class GroupedProduct
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(CanBeNull = false)]
			public string? Name { get; set; }

			[Association(
				ThisKey  = nameof(Id),
				OtherKey = nameof(GroupedProductAttributeMap.ProductId))]
			public GroupedProductAttributeMap? AtributeMapping { get; set; }
		}

		[Table]
		sealed class GroupedProductAttribute
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(CanBeNull = false)]
			public string? Name { get; set; }

			[Association(
				ThisKey  = nameof(Id),
				OtherKey = nameof(GroupedProductAttributeMap.ProductAttributeId))]
			public GroupedProductAttributeMap? AtributeMapping { get; set; }

		}

		[Table]
		sealed class GroupedProductAttributeMap
		{
			[PrimaryKey]
			public int ProductId { get; set; }

			[PrimaryKey]
			public int ProductAttributeId { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2665")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void GroupByEntityInCorrelatedAnySubquery([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using (db.CreateLocalTable<GroupedProduct>())
			using (db.CreateLocalTable<GroupedProductAttribute>())
			using (db.CreateLocalTable<GroupedProductAttributeMap>())
			{
				var query = from p in db.GetTable<GroupedProduct>()
							join pam in  db.GetTable<GroupedProductAttributeMap>() on p.Id equals pam.ProductId
							group p by p into groupedProduct
							where groupedProduct.Count() == 1
							select groupedProduct.Key;

				var query2 = from pam in db.GetTable<GroupedProductAttributeMap>()
							 join pa in db.GetTable<GroupedProductAttribute>() on pam.ProductAttributeId equals pa.Id
							 where query.Any(p => p.Id >= pam.ProductId)
							 select pa.Id;

				var res = query2.ToList();

				Assert.That(res, Is.Empty);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/352")]
		public void GroupByWithCorrelatedFirstOrDefaultOnNorthwind([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var zz =
					from e in db.Employee
					from et in db.EmployeeTerritory
					where et.EmployeeID == e.EmployeeID
					group e by new { e.EmployeeID }
					into g
					select new
					{
						g.Key.EmployeeID,
						//g.FirstOrDefault().FirstName,
						db.Employee.FirstOrDefault(em => em.EmployeeID == g.Key.EmployeeID)!.FirstName,
					};

			//    zz = zz.OrderBy(a => a.FirstName);

			var res = zz.ToList();
		}

		[Table]
		public class GroupedLeftJoinPrimary
		{
			[Column("id")] public int ID { get;   set; } // integer
			[Column("id2")] public int ID2 { get; set; } // integer
			[Column("id3")] public int ID3 { get; set; } // integer
		}

		[Table]
		public class GroupedLeftJoinSecondary
		{
			[Column("id")] public int ID { get;   set; } // integer
			[Column("id2")] public int ID2 { get; set; } // integer
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3636")]
		public void GroupedLeftJoinWithParameterizedFilter([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllClickHouse)] string context, [Values(2, 85)] int myId)
		{
			var data1 = new[] { new GroupedLeftJoinPrimary { ID = 1, ID2 = 2 }, new GroupedLeftJoinPrimary { ID = 2, ID2 = 2 }, new GroupedLeftJoinPrimary { ID = 2, ID2 = 85 } };
			var data2 = new[] { new GroupedLeftJoinSecondary { ID = 1, ID2 = 2 }, new GroupedLeftJoinSecondary { ID = 2, ID2 = 2 }, new GroupedLeftJoinSecondary { ID = 2, ID2 = 85 } };

			using var db     = GetDataContext(context, o => o.UseGuardGrouping(false));
			using var table1 = db.CreateLocalTable(data1);
			using var table2 = db.CreateLocalTable(data2);

			var query =
				from s in db.GetTable<GroupedLeftJoinPrimary>().Where(x => x.ID2 == myId)
				join o in db.GetTable<GroupedLeftJoinSecondary>().Where(x => x.ID2 == myId) on s.ID equals o.ID into temp1
				from order in temp1.DefaultIfEmpty()
				group new { s, order } by s.ID
				into g
				select g;

			var result      = query.OrderBy(x => x.Key).First();
			var groupResult = result.ToArray();

			groupResult.Select(x => x.s.ID2).ShouldAllBe(id => id == myId);

			if (myId == 2)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result.Key, Is.EqualTo(1));

					Assert.That(groupResult, Has.Length.EqualTo(1));
					Assert.That(groupResult[0].s.ID, Is.EqualTo(1));
					Assert.That(groupResult[0].s.ID2, Is.EqualTo(2));
					Assert.That(groupResult[0].s.ID3, Is.Zero);
					Assert.That(groupResult[0].order.ID, Is.EqualTo(1));
					Assert.That(groupResult[0].order.ID2, Is.EqualTo(2));
				}
			}
			else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result.Key, Is.EqualTo(2));

					Assert.That(groupResult, Has.Length.EqualTo(1));
					Assert.That(groupResult[0].s.ID, Is.EqualTo(2));
					Assert.That(groupResult[0].s.ID2, Is.EqualTo(85));
					Assert.That(groupResult[0].s.ID3, Is.Zero);
					Assert.That(groupResult[0].order.ID, Is.EqualTo(2));
					Assert.That(groupResult[0].order.ID2, Is.EqualTo(85));
				}
			}
		}

		[Table]
		public class GroupedSumProduct
		{
			[Column, PrimaryKey] public int Id { get; set; }
			[Column] public string? Name { get; set; }
		}

		[Table]
		public class GroupedSumLineItem
		{
			[Column, PrimaryKey] public int Id { get; set; }
			[Column] public int ProductId { get; set; }
			[Column] public int Quantity { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5256")]
		public void NestedSubqueryWithGroupedAggregationsSumOfSums([DataSources] string context)
		{
			var productsData = new[]
			{
				new GroupedSumProduct { Id = 1, Name = "Product1" },
				new GroupedSumProduct { Id = 2, Name = "Product2" },
				new GroupedSumProduct { Id = 3, Name = "Product3" }
			};

			var purchaseOrderLineItemsData = new[]
			{
				new GroupedSumLineItem { Id = 1, ProductId = 1, Quantity = 10 },
				new GroupedSumLineItem { Id = 2, ProductId = 1, Quantity = 20 },
				new GroupedSumLineItem { Id = 3, ProductId = 2, Quantity = 15 },
				new GroupedSumLineItem { Id = 4, ProductId = 2, Quantity = 25 },
				new GroupedSumLineItem { Id = 5, ProductId = 3, Quantity = 5 }
			};

			using var db = GetDataContext(context);
			using var products = db.CreateLocalTable(productsData);
			using var purchaseOrderLineItems = db.CreateLocalTable(purchaseOrderLineItemsData);

			// This query reproduces the issue: nested subquery with grouped aggregations
			// where Sum() is applied both inside the group selection and on the outer result set
			var query =
				from product in db.GetTable<GroupedSumProduct>()
				select new
				{
					ProductId = product.Id,
					OnOrder = (
						from s in db.GetTable<GroupedSumLineItem>()
						group s by s.Id into testGroup
						select testGroup.Sum(x => (decimal?)x.Quantity)
					).Sum() ?? 0
				};

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsRequiredOuterJoins(TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllNativeAccess, TestProvName.AllDB2, TestProvName.AllOracle11)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5256")]
		public void NestedSubqueryWithGroupedAggregationsFilteredSumOfSums([DataSources(TestProvName.AllSybase)] string context)
		{
			var productsData = new[]
			{
				new GroupedSumProduct { Id = 1, Name = "Product1" },
				new GroupedSumProduct { Id = 2, Name = "Product2" },
				new GroupedSumProduct { Id = 3, Name = "Product3" }
			};

			var purchaseOrderLineItemsData = new[]
			{
				new GroupedSumLineItem { Id = 1, ProductId = 1, Quantity = 10 },
				new GroupedSumLineItem { Id = 2, ProductId = 1, Quantity = 20 },
				new GroupedSumLineItem { Id = 3, ProductId = 2, Quantity = 15 },
				new GroupedSumLineItem { Id = 4, ProductId = 2, Quantity = 25 },
				new GroupedSumLineItem { Id = 5, ProductId = 3, Quantity = 5 }
			};

			using var db = GetDataContext(context);
			using var products = db.CreateLocalTable(productsData);
			using var purchaseOrderLineItems = db.CreateLocalTable(purchaseOrderLineItemsData);

			// Variation with filtering by ProductId in the subquery
			var query =
				from product in db.GetTable<GroupedSumProduct>()
				select new
				{
					ProductId = product.Id,
					OnOrder = (
						from s in db.GetTable<GroupedSumLineItem>()
						where s.ProductId == product.Id
						group s by s.Id into testGroup
						select testGroup.Sum(x => (decimal?)x.Quantity)
					).Sum() ?? 0
				};

			AssertQuery(query);
		}

		public enum AisleStatus
		{
			Available,
			OutOfOrder,
		}

		public enum OptimizationLevel
		{
			Off,
			On
		}

		public enum ChannelStatus
		{
			Available,
		}

		[Table]
		public class GroupKeyAisle
		{
			[Column(IsPrimaryKey = true)] public Guid Id { get; set; }
			[Column] public AisleStatus Status { get; set; }
			[Column] public AisleStatus GroupStatus { get; set; }
			[Column] public OptimizationLevel OptimizationMaxLevel { get; set; }

			[Column] public string? AdditionalField1 { get; set; }
			[Column] public string? AdditionalField2 { get; set; }
			[Column] public string? AdditionalField3 { get; set; }
		}

		[Table]
		public class GroupKeyAisleResourcePoint
		{
			[Column(IsPrimaryKey = true)] public Guid AisleId { get; set; }
			[Column(IsPrimaryKey = true)] public Guid ResourcePointId { get; set; }
		}

		[Table]
		public class GroupKeyResourcePoint
		{
			[Column(IsPrimaryKey = true)] public Guid Id { get; set; }
			[Column] public int Nr { get; set; }
			[Column] public bool IsSrm { get; set; }
			[Column] public bool OutOfOrder { get; set; }
		}

		[Table]
		public class GroupKeyShelf
		{
			[Column(IsPrimaryKey = true)] public Guid Id { get; set; }
			[Column] public Guid AisleID { get; set; }
			[Column] public bool ServerOnlyText { get; set; }
			[Column] public int DepthCoordinate { get; set; }
		}

		[Table]
		public class GroupKeyChannel
		{
			[Column(IsPrimaryKey = true)] public Guid Id { get; set; }
			[Column] public ChannelStatus Status { get; set; }
			[Column] public Guid AisleID { get; set; }
		}

		public class SRMInfeedPoint
		{
			public GroupKeyAisle? Aisle;
			public readonly GroupKeyResourcePoint WmsResourcePoint;
			public int SumCharge;
			public int SumMaterial;
			public int SumPallets;
			public int MaxAisleBalanceDifference;
			public int MaxDepthAvailableShelfs;
			public int MaxDepthAllShelfs;
			public int MaxHeightClassAllShelfs;
			public int MaxWidthClassAllShelfs;
			public int MaxLengthClassAllShelfs;
			public decimal? MaxWeightAllShelfs;
			public int CountFreeShelfs;
			public Dictionary<int, int>? CountFreeShelfsAtHeightClass;
			public int CountFreeChannels;
			public int FreeMoves;

			public SRMInfeedPoint(GroupKeyAisle aisle, GroupKeyResourcePoint wmsResourcePoint, int maxAisleBalanceDifference, int countFreeChannels)
			{
				Aisle = aisle;
				WmsResourcePoint = wmsResourcePoint;
				SumCharge = 0;
				SumMaterial = 0;
				SumPallets = 0;
				MaxAisleBalanceDifference = maxAisleBalanceDifference <= 0 ? 1 : maxAisleBalanceDifference;
				MaxDepthAvailableShelfs = Int32.MaxValue;
				MaxDepthAllShelfs = Int32.MaxValue;
				MaxHeightClassAllShelfs = Int32.MaxValue;
				MaxWidthClassAllShelfs = Int32.MaxValue;
				MaxLengthClassAllShelfs = Int32.MaxValue;
				MaxWeightAllShelfs = null;
				CountFreeShelfs = 0;
				CountFreeChannels = countFreeChannels;
				FreeMoves = Int32.MaxValue;
				CountFreeShelfsAtHeightClass = null;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5362")]
		public void GroupingKeyShouldFullyMaterialize([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var aisleId = TestData.Guid1;
			var rpId    = TestData.Guid2;
			var ssId    = TestData.Guid3;
			var chId    = TestData.Guid4;

			using var aisle = db.CreateLocalTable<GroupKeyAisle>([new GroupKeyAisle() { Id = aisleId, AdditionalField1 = "test", OptimizationMaxLevel = OptimizationLevel.On }]);
			using var refTable = db.CreateLocalTable<GroupKeyAisleResourcePoint>([new GroupKeyAisleResourcePoint() { AisleId = aisleId, ResourcePointId = rpId }]);
			using var rps = db.CreateLocalTable<GroupKeyResourcePoint>([new GroupKeyResourcePoint() { Id = rpId, IsSrm = true }]);
			using var shelfs = db.CreateLocalTable<GroupKeyShelf>([new GroupKeyShelf() { Id = ssId, AisleID = aisleId }]);
			using var channels = db.CreateLocalTable<GroupKeyChannel>([new GroupKeyChannel() { Id = chId, AisleID = aisleId }]);

			var dict = (
				from a in db.GetTable<GroupKeyAisle>()
				join refrpa in db.GetTable<GroupKeyAisleResourcePoint>() on a.Id equals refrpa.AisleId
				join rp in db.GetTable<GroupKeyResourcePoint>() on refrpa.ResourcePointId equals rp.Id
				join ss in db.GetTable<GroupKeyShelf>() on a.Id equals ss.AisleID
				where a.Status               != AisleStatus.OutOfOrder &&
				      a.GroupStatus          != AisleStatus.OutOfOrder &&
				      a.OptimizationMaxLevel > OptimizationLevel.Off   &&
				      rp.IsSrm                                         &&
				      !rp.OutOfOrder
				group new { a, rp, ss } by new { a, rp }
				into g
				select new SRMInfeedPoint(
					g.Key.a,
					g.Key.rp,
					g.Max(x => x.ss.DepthCoordinate),
					(from c in db.GetTable<GroupKeyChannel>()
						where c.Status  == ChannelStatus.Available &&
						      c.AisleID == g.Key.a.Id
						select c).Count())
			).ToDictionary(srm => srm.Aisle!.Id);

			dict!.First().Value!.Aisle!.AdditionalField1.ShouldBe("test");
		}

		[Table]
		public class DateRanges
		{
			[Column] public int Year { get; set; }
		}

		[Table]
		public class SmallerDateRanges
		{
			[Column] public int Year { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5381")]
		public void JoinToNonGroupedAggregationQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var dateRangesData = new[]
			{
				new DateRanges { Year = 2020 },
				new DateRanges { Year = 2021 },
				new DateRanges { Year = 2022 }
			};

			var smallerDateRangesData = new[]
			{
				new SmallerDateRanges { Year = 2020 },
				new SmallerDateRanges { Year = 2021 }
			};

			using var db = GetDataContext(context);
			using var dateRanges = db.CreateLocalTable(dateRangesData);
			using var smallerDateRanges = db.CreateLocalTable(smallerDateRangesData);

			var aggregation =
				from dr in dateRanges
				group dr by Sql.GroupBy.None
				into grouping
				select new
				{
					MinYear = grouping.Min(d => d.Year), 
					MaxYear = grouping.Max(d => d.Year)
				};

			var query =
				from a in aggregation
				from t in smallerDateRanges.Where(t => a.MinYear <= t.Year && a.MaxYear >= t.Year)
				select t.Year;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5381")]
		public void JoinToNonGroupedAggregationWithCount([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var dateRangesData = new[]
			{
				new DateRanges { Year = 2020 },
				new DateRanges { Year = 2021 },
				new DateRanges { Year = 2022 }
			};

			var smallerDateRangesData = new[]
			{
				new SmallerDateRanges { Year = 2020 },
				new SmallerDateRanges { Year = 2021 }
			};

			using var db = GetDataContext(context);
			using var dateRanges = db.CreateLocalTable(dateRangesData);
			using var smallerDateRanges = db.CreateLocalTable(smallerDateRangesData);

			var aggregation =
				from dr in dateRanges
				group dr by Sql.GroupBy.None
				into grouping
				select new
				{
					MinYear = grouping.Min(d => d.Year), 
					MaxYear = grouping.Max(d => d.Year), 
					Count = grouping.Count()
				};

			var query =
				from a in aggregation
				from t in smallerDateRanges.Where(t => a.MinYear <= t.Year && a.MaxYear >= t.Year)
				select new { t.Year, a.Count };

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByConcatKeyCount([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
			var actual   = db.GetTable<Person>()
					.GroupBy(_ => Sql.Concat("test", _.Patient!.Diagnosis))
					.Count();

			var expected = Person
					.GroupBy(_ => _.Patient == null ? null : Sql.Concat("test", _.Patient.Diagnosis))
					.Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByConcatenatedKeyLongCount([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
			var actual    = db.GetTable<Person>()
					.GroupBy(_ => "test" + _.Patient!.Diagnosis)
					.LongCount();

			var expected = Person
					.GroupBy(_ => _.Patient == null ? null : "test" + _.Patient!.Diagnosis)
					.LongCount();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByHavingCount([DataSources(false, TestProvName.AllNativeAccess, TestProvName.AllOracle, TestProvName.AllSybase, TestProvName.AllMySql, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataConnection(context);
			var actual = db.GetTable<Person>()
					.GroupBy(_ => "test" + _.Patient!.Diagnosis)
					.Having(_ => _.Key != null)
					.Count();

			var expected = Person
					.GroupBy(_ => "test" + _.Patient?.Diagnosis)
					.Where(_ => _.Key != null)
					.Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByHavingLongCount([DataSources(false, TestProvName.AllNativeAccess, TestProvName.AllOracle, TestProvName.AllSybase, TestProvName.AllMySql, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataConnection(context);
			var actual = db.GetTable<Person>()
					.GroupBy(_ => "test" + _.Patient!.Diagnosis)
					.Having(_ => _.Key != null)
					.LongCount();

			var expected = Person
					.GroupBy(_ => "test" + _.Patient?.Diagnosis)
					.Where(_ => _.Key != null)
					.LongCount();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByKeySelectCount([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
			var actual = db.GetTable<Person>()
					.GroupBy(_ => "test" + _.Patient!.Diagnosis)
					.Select(_ => _.Key)
					.Count();

			var expected = Person
					.GroupBy(_ => _.Patient == null ? null : "test" + _.Patient.Diagnosis)
					.Select(_ => _.Key)
					.Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByKeySelectLongCount([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
			var actual = db.GetTable<Person>()
					.GroupBy(_ => "test" + _.Patient!.Diagnosis)
					.Select(_ => _.Key)
					.LongCount();

			var expected = Person
					.GroupBy(_ => _.Patient == null ? null : "test" + _.Patient.Diagnosis)
					.Select(_ => _.Key)
					.LongCount();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByHavingKeySelectCount([DataSources(false, TestProvName.AllNativeAccess, TestProvName.AllOracle, TestProvName.AllSybase, TestProvName.AllMySql, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataConnection(context);
			var actual = db.GetTable<Person>()
					.GroupBy(_ => "test" + _.Patient!.Diagnosis)
					.Having(_ => _.Key != null)
					.Select(_ => _.Key)
					.Count();

			var expected = Person
					.GroupBy(_ => "test" + _.Patient?.Diagnosis)
					.Where(_ => _.Key != null)
					.Select(_ => _.Key)
					.Count();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/781")]
		public void GroupByHavingKeySelectLongCount([DataSources(false,
				TestProvName.AllNativeAccess, TestProvName.AllOracle, TestProvName.AllSybase,
				TestProvName.AllMySql, ProviderName.SqlCe)]
			string context)
		{
			using var db = GetDataConnection(context);
			var actual = db.GetTable<Person>()
					.GroupBy(_ => "test" + _.Patient!.Diagnosis)
					.Having(_ => _.Key != null)
					.Select(_ => _.Key)
					.LongCount();

			var expected = Person
					.GroupBy(_ => "test" + _.Patient?.Diagnosis)
					.Where(_ => _.Key != null)
					.Select(_ => _.Key)
					.LongCount();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual, Is.EqualTo(expected));
				Assert.That(db.LastQuery!.IndexOf("COUNT", StringComparison.OrdinalIgnoreCase), Is.Not.EqualTo(-1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/528")]
		public void GroupByWithGroupItemsAsListLazy([DataSources] string context)
		{
			//using (new AllowMultipleQuery())
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var expected =    Person.GroupBy(_ => _.FirstName).Select(_ => new { _.Key, Data = _.ToList() });
			var result   = db.Person.GroupBy(_ => _.FirstName).Select(_ => new { _.Key, Data = _.ToList() });

			foreach (var re in result)
			{
				var ex = expected.Single(_ => _.Key == re.Key);

				AreEqual(ex.Data, re.Data);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/528")]
		public void GroupByWithGroupItemsAsListMaterialized([DataSources] string context)
		{
			//using (new AllowMultipleQuery())
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var expected =    Person.GroupBy(_ => _.FirstName).Select(_ => new { _.Key, Data = _.ToList() }).ToList();
			var result   = db.Person.GroupBy(_ => _.FirstName).Select(_ => new { _.Key, Data = _.ToList() }).ToList();

			foreach (var re in result)
			{
				var ex = expected.Single(_ => _.Key == re.Key);

				AreEqual(ex.Data, re.Data);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/528")]
		public void GroupByWithGroupAsEnumerableData([DataSources] string context)
		{
			//using (new AllowMultipleQuery())
			using var db = GetDataContext(context, o => o.UseGuardGrouping(false));
			var expected =    Person.GroupBy(_ => _.FirstName).Select(_ => new { _.Key, Data = _ });
			var result   = db.Person.GroupBy(_ => _.FirstName).Select(_ => new { _.Key, Data = _ });

			foreach (var re in result)
			{
				var ex = expected.Single(_ => _.Key == re.Key);

				AreEqual(ex.Data.ToList(), re.Data.ToList());
			}
		}

		sealed class ConvertedPayment
		{
			public int Id      { get; set; }
			public int GroupId { get; set; }
			public int Cents   { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6228")]
		public void SumOfConvertedColumnComparedWithParameter(
			// SQLite and SQL Server 2022: SUM of a converted column compared with a parameter sent it unconverted; fixed, so none is gated; DuckDB is the control
			[IncludeDataSources(true, TestProvName.AllSQLiteBase, TestProvName.AllSqlServer2022, ProviderName.DuckDB)] string context)
		{
			var ms = new MappingSchema();
			var entity = new FluentMappingBuilder(ms)
				.Entity<ConvertedPayment>();
			entity
				.Property(e => e.Cents)
				.HasConversion(v => v * 100, v => v / 100);
			entity.Build();

			using var db  = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable(
			[
				new ConvertedPayment { Id = 1, GroupId = 1, Cents = 1 },
				new ConvertedPayment { Id = 2, GroupId = 1, Cents = 2 },
				new ConvertedPayment { Id = 3, GroupId = 1, Cents = 4 },
			]);

			// stored values are 100, 200 and 400, so the parameter must be converted to 700
			var total = 7;

			var result = tbl
				.GroupBy(x => x.GroupId)
				.Where(g => g.Sum(x => x.Cents) == total)
				.Select(g => g.Key)
				.ToList();

			result.ShouldBe([1]);
		}

		[ActiveIssue(6392, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2, 3, 5, 7]{1}but was",
			Details = "NOT EXISTS over an ungrouped aggregate with HAVING is folded to TRUE, so every parent is returned; measured on all local providers.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6392")]
		public void ExistsOverUngroupedAggregateWithHaving([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sums = Child
				.GroupBy(c => c.ParentID)
				.Select(g => g.Sum(c => c.ChildID))
				.OrderBy(s => s)
				.ToList();

			var limit = sums[sums.Count / 2];

			var expectedNotExists = Parent
				.Where(p => !Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => 1)
					.Where(g => g.Sum(c => c.ChildID) > limit)
					.Select(g => g.Sum(c => c.ChildID))
					.Any())
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			var expectedExists = Parent
				.Where(p => Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => 1)
					.Where(g => g.Sum(c => c.ChildID) > limit)
					.Select(g => g.Sum(c => c.ChildID))
					.Any())
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			// the limit splits the parents, so a folded EXISTS cannot match both expectations
			expectedNotExists.ShouldNotBeEmpty();
			expectedExists.ShouldNotBeEmpty();

			var notExists = db.Parent
				.Where(p => !db.Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => 1)
					.Having(g => g.Sum(c => c.ChildID) > limit)
					.Select(g => g.Sum(c => c.ChildID))
					.Any())
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			var exists = db.Parent
				.Where(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.GroupBy(c => 1)
					.Having(g => g.Sum(c => c.ChildID) > limit)
					.Select(g => g.Sum(c => c.ChildID))
					.Any())
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			notExists.ShouldBe(expectedNotExists);
			exists.ShouldBe(expectedExists);
		}

		[Sql.Extension("{value} BETWEEN {low} AND {high}", IsPredicate = true, ServerSideOnly = true)]
		static bool UserBetween([ExprParameter] int value, [ExprParameter] int low, [ExprParameter] int high)
			=> throw new InvalidOperationException();

		[ActiveIssue(6549, Configurations = [TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllSqlCe, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllSybase, TestProvName.AllClickHouse], ErrorMessage = "g_2",
			Details = "The predicate extension over an aggregate is placed inside the GROUP BY subquery and reads the subquery's own alias; measured on SQLite, DuckDB, SqlCe, PostgreSQL 18, SQL Server 2022, MySqlConnector 8.0, Sybase.Managed and ClickHouse")]
		[ActiveIssue(6549, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00904: \"G_2\"",
			Details = "The predicate extension reads the GROUP BY subquery's own alias; measured on Oracle 11 Managed")]
		[ActiveIssue(6549, Configuration = TestProvName.AllFirebird, ErrorMessage = "SQL error code = -206",
			Details = "The predicate extension reads the GROUP BY subquery's own alias; measured on Firebird 5")]
		[ActiveIssue(6549, Configuration = TestProvName.AllDB2, ErrorMessage = "42703",
			Details = "The predicate extension reads the GROUP BY subquery's own alias (SQLSTATE 42703, undefined column); measured on DB2")]
		[ActiveIssue(6549, Configuration = TestProvName.AllYdb, ErrorMessage = "Column must either be a key column in GROUP BY",
			Details = "The predicate extension is placed inside the GROUP BY query; measured on YDB")]
		[ActiveIssue(6549, Configuration = TestProvName.AllAccessOleDb, ErrorMessage = "No value given for one or more required parameters",
			Details = "The out-of-scope alias is read by Access as a parameter; measured on Access.Ace.OleDb")]
		[ActiveIssue(6549, Configuration = TestProvName.AllAccessOdbc, ErrorMessage = "Too few parameters. Expected 1",
			Details = "The out-of-scope alias is read by Access as a parameter; measured on CI: Access.Ace.Odbc, Access.Jet.Odbc")]
		[ActiveIssue(6549, Configuration = TestProvName.AllAccessLibRed, ErrorMessage = "Column 'g_2.InRange' was not found",
			Details = "The predicate extension reads the GROUP BY subquery's own alias; measured on CI: Access.LibRed.Accdb/Mdb")]
		[ActiveIssue(6549, Configuration = TestProvName.AllInformix, ErrorMessage = "SQL0217W",
			Details = "The predicate extension is placed inside the GROUP BY subquery; measured on CI: Informix.DB2")]
		[ActiveIssue(6549, Configuration = TestProvName.AllSapHana, ErrorMessage = "invalid column name: g_2.InRange",
			Details = "The predicate extension reads the GROUP BY subquery's own alias; measured on CI: SapHana.Native, SapHana.Odbc")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6549")]
		public void PredicateExtensionOverAggregateInGroupBySubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Person
				.GroupBy(p => p.FirstName)
				.Where(g => g.Sum(x => x.ID) < 2 || g.Sum(x => x.ID) > 3)
				.Select(g => new { FirstName = g.Key, InRange = g.Max(x => x.ID) >= 1 && g.Max(x => x.ID) <= 3 })
				.OrderBy(r => r.FirstName)
				.ToList();

			expected.ShouldNotBeEmpty();

			// the issue's shape: the where keeps the GROUP BY query as a subquery; no orderby, which would change that shape
			var query =
				from p in db.Person
				group p by new { p.FirstName } into g
				where Sql.NotBetween(g.Sum(x => x.ID), 2, 3)
				select new
				{
					g.Key.FirstName,
					InRange = UserBetween(g.Max(x => x.ID), 1, 3),
				};

			query
				.ToList()
				.OrderBy(r => r.FirstName)
				.ToList()
				.ShouldBe(expected);
		}

		sealed class CountedRow
		{
			public int C;
		}

		[ActiveIssue(6604, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was", Details = "The inner aggregate is dropped and the source rows are counted; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6604")]
		public void AggregateOverRowOfEarlierAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Child
				.GroupBy(t => 0)
				.Select(g => new CountedRow { C = g.Count() })
				.GroupBy(c => 0)
				.Select(g => g.Count())
				.ToList();

			expected.ShouldBe(new[] { 1 });

			var actual = db.Child
				.GroupBy(t => 0)
				.Select(g => new CountedRow { C = g.Count() })
				.GroupBy(c => 0)
				.Select(g => g.Count())
				.ToList();

			actual.ShouldBe(expected);
		}

		[ActiveIssue(6604, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was", Details = "The inner aggregate is dropped and the source rows are counted; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6604")]
		public void AggregateOverRowOfEarlierAggregateAnonymous([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var actual = db.Child
				.GroupBy(t => 0)
				.Select(g => new { C = g.Count() })
				.GroupBy(c => 0)
				.Select(g => g.Count())
				.ToList();

			actual.ShouldBe(new[] { 1 });
		}

		sealed class AsSqlGroupedRow
		{
			[PrimaryKey] public int Id { get; set; }
			             public int V  { get; set; }

			public static AsSqlGroupedRow[] Data =>
			[
				new() { Id = 1, V = 5 },
				new() { Id = 2, V = 7 },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6609")]
		public void AsSqlOverAggregateGroupedByPrimaryKey([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(AsSqlGroupedRow.Data);

			var query = table
				.GroupBy(r => r.Id)
				.Select(g => Sql.AsSql(g.Max(r => r.V) + 1));

			query
				.ToList()
				.OrderBy(v => v)
				.ShouldBe(new[] { 6, 8 });
		}
	}
}
