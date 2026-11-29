using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	// An eager-loaded collection is matched to its parent row by a key that the loader reads from the parent query.
	// When the parent row comes out of an operator with set semantics (Distinct, Union, Except, Intersect, GroupBy),
	// the key must be one of the values that operator produces: a column added below it changes which rows it keeps.
	// A computed member (c.Id / 10) is where this goes wrong, because its operands are not the projected value.
	[TestFixture]
	public class EagerLoadingSetSemanticsTests : TestBase
	{
		// CteUnion is left out: it fails on a computed member of the parent projection before it gets to the key
		// (https://github.com/linq2db/linq2db/issues/5823).
		static readonly EagerLoadingStrategy[] Strategies = [EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery];

		[Table]
		sealed class SetParent
		{
			[PrimaryKey] public int Id { get; set; }

			public static readonly SetParent[] Data = Enumerable.Range(1, 4).Select(i => new SetParent { Id = i }).ToArray();
		}

		[Table]
		sealed class SetChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }

			// parent p owns p rows with ids p * 10 .. p * 10 + p - 1, so Id / 10 == ParentId
			public static readonly SetChild[] Data = Enumerable.Range(1, 4)
				.SelectMany(p => Enumerable.Range(0, p).Select(i => new SetChild { Id = p * 10 + i, ParentId = p }))
				.ToArray();
		}

		[Table]
		sealed class SetGrandChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }

			public static readonly SetGrandChild[] Data = SetChild.Data
				.Select(c => new SetGrandChild { Id = c.Id * 100, ParentId = c.ParentId })
				.ToArray();
		}

		sealed class SetKey
		{
			public int K { get; set; }

			[Association(ThisKey = nameof(K), OtherKey = nameof(SetChild.ParentId))]
			public List<SetChild> Kids { get; set; } = null!;
		}

		static readonly string[] AllKeys = ["1:10", "2:20,21", "3:30,31,32", "4:40,41,42,43"];

		static string[] Format<T>(IEnumerable<T> rows, Func<T, int> key, Func<T, IEnumerable<int>> kids)
		{
			return rows
				.Select(r => key(r).ToString(CultureInfo.InvariantCulture) + ":" + string.Join(",", kids(r).OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id / 10 })
				.Distinct()
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(AllKeys);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctPlainColumnThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.ParentId })
				.Distinct()
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(AllKeys);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctTwoComputedMembersThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id / 10, Odd = c.Id % 2 })
				.Distinct()
				.Select(x => new { x.K, x.Odd, Kids = tc.Where(c => c.ParentId == x.K && c.Id % 2 == x.Odd).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K * 10 + r.Odd, r => r.Kids).ShouldBe(["10:10", "20:20", "21:21", "30:30,32", "31:31", "40:40,42", "41:41,43"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctConditionalMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id > 25 ? 3 : c.ParentId })
				.Distinct()
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(["1:10", "2:20,21", "3:30,31,32"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenOrderedTakeThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id / 10 })
				.Distinct()
				.OrderBy(x => x.K)
				.Take(3)
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(["1:10", "2:20,21", "3:30,31,32"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenAssociation([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new SetKey { K = c.Id / 10 })
				.Distinct()
				.Select(x => new { x.K, Kids = x.Kids.Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(AllKeys);
		}

		// The child-level Distinct is correlated to the parent through a column it does not project, so it needs an
		// APPLY / LATERAL join: SQLite refuses the query with "Provider does not support correlated subqueries".
		// Default only: KeyedQuery fails on this shape even with a plain column, CteUnion on the nested collection
		// key (https://github.com/linq2db/linq2db/issues/6525).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenCollectionInChild([IncludeDataSources(true, TestProvName.WithApplyJoin)] string context)
		{
			using var db = GetDataContext(context);
			using var tp = db.CreateLocalTable(SetParent.Data);
			using var tc = db.CreateLocalTable(SetChild.Data);
			using var tg = db.CreateLocalTable(SetGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { K = c.Id / 10 })
						.Distinct()
						.Select(x => new { x.K, Grand = tg.Where(g => g.ParentId == x.K).Select(g => g.Id).ToList() })
						.ToList(),
				})
				.ToList();

			var formatted = result
				.OrderBy(r => r.Id)
				.Select(r => r.Id.ToString(CultureInfo.InvariantCulture) + "=" + string.Join(";", Format(r.Children, c => c.K, c => c.Grand)))
				.ToArray();

			formatted.ShouldBe(["1=1:1000", "2=2:2000,2100", "3=3:3000,3100,3200", "4=4:4000,4100,4200,4300"]);
		}

		// The other set-semantic operators already read the key from their own output; these keep them to it.

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void UnionComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id / 10 })
				.Union(tc.Select(c => new { K = c.ParentId }))
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(AllKeys);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void ExceptComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id / 10 })
				.Except(tc.Where(c => c.ParentId == 1).Select(c => new { K = c.ParentId }))
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(["2:20,21", "3:30,31,32", "4:40,41,42,43"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void IntersectComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id / 10 })
				.Intersect(tc.Where(c => c.ParentId != 1).Select(c => new { K = c.ParentId }))
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(["2:20,21", "3:30,31,32", "4:40,41,42,43"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void GroupByComputedKeyThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.GroupBy(c => c.Id / 10)
				.Select(g => new { K = g.Key, Kids = tc.Where(c => c.ParentId == g.Key).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids).ShouldBe(AllKeys);
		}
	}
}
