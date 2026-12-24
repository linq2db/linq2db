using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;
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
		// CteUnion is left out where a single collection reads a computed member of the parent projection: it fails
		// on that before it gets to the key (https://github.com/linq2db/linq2db/issues/5823). Where it does run
		// (two collections), it is in AllStrategies.
		static readonly EagerLoadingStrategy[] Strategies    = [EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery];
		static readonly EagerLoadingStrategy[] AllStrategies = [EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion];

		[Table]
		sealed class SetParent
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(SetChild.ParentId))]
			public List<SetChild> Children { get; set; } = null!;

			public static readonly SetParent[] Data = Enumerable
				.Range(1, 4)
				.Select(i => new SetParent { Id = i })
				.ToArray();
		}

		[Table]
		sealed class SetChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(SetParent.Id))]
			public SetParent? Parent { get; set; }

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

		sealed class SetValue
		{
			public int M { get; set; }
		}

		readonly struct SetPair<TKey, TValue>
		{
			public SetPair(TKey key, TValue value)
			{
				Key   = key;
				Value = value;
			}

			public readonly TKey   Key;
			public readonly TValue Value;
		}

		sealed class SetKey
		{
			public int K { get; set; }

			[Association(ThisKey = nameof(K), OtherKey = nameof(SetChild.ParentId))]
			public List<SetChild> Kids { get; set; } = null!;
		}

		// The divisions below take the remainder off first: (c.Id - c.Id % 10) / 10, not c.Id / 10. C# truncates an
		// integer division, but Oracle, MySQL, Access, ClickHouse, Informix and SAP HANA divide exactly, so a bare
		// c.Id / 10 gives each child a value of its own there and the DISTINCT keeps every row.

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
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Distinct()
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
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

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctTwoComputedMembersThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			if (strategy == EagerLoadingStrategy.KeyedQuery && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10, Odd = c.Id % 2 })
				.Distinct()
				.Select(x => new { x.K, x.Odd, Kids = tc.Where(c => c.ParentId == x.K && c.Id % 2 == x.Odd).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K * 10 + r.Odd, r => r.Kids)
				.ShouldBe(["10:10", "20:20", "21:21", "30:30,32", "31:31", "40:40,42", "41:41,43"]);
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

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(["1:10", "2:20,21", "3:30,31,32"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		// Sybase: the collection's query needs the ordered TOP of the parent rows as a correlated subquery.
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		public void DistinctComputedMemberThenOrderedTakeThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Distinct()
				.OrderBy(x => x.K)
				.Take(3)
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(["1:10", "2:20,21", "3:30,31,32"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenAssociation([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new SetKey { K = (c.Id - c.Id % 10) / 10 })
				.Distinct()
				.Select(x => new { x.K, Kids = x.Kids.Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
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
						.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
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

		// The same boundary without eager loading: a computed value read back from a DISTINCT row through a nested
		// object, a constructor, or an outer join must be the DISTINCT column, not its operands.

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctNestedComputedMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { A = new { K = (c.Id - c.Id % 10) / 10 } })
				.Distinct()
				.Select(x => new { x.A.K })
				.ToList();

			result
				.Select(r => r.K)
				.OrderBy(k => k)
				.ShouldBe([1, 2, 3, 4]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctPlainAndNestedComputedMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tc = db.CreateLocalTable(SetChild.Data);

			var anonymous = tc
				.Select(c => new { Key = c.ParentId, Detail = new { M = c.Id % 2 } })
				.Distinct()
				.Select(e => new { e.Key, e.Detail.M })
				.ToList();

			var constructed = tc
				.Select(c => new SetPair<int, int>(c.ParentId, c.Id % 2))
				.Distinct()
				.Select(e => new { e.Key, M = e.Value })
				.ToList();

			var nested = tc
				.Select(c => new SetPair<int, SetValue>(c.ParentId, new SetValue { M = c.Id % 2 }))
				.Distinct()
				.Select(e => new { e.Key, e.Value.M })
				.ToList();

			string[] expected = ["1:0", "2:0", "2:1", "3:0", "3:1", "4:0", "4:1"];

			anonymous
				.Select(r => r.Key.ToString(CultureInfo.InvariantCulture) + ":" + r.M.ToString(CultureInfo.InvariantCulture))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(expected);
			constructed
				.Select(r => r.Key.ToString(CultureInfo.InvariantCulture) + ":" + r.M.ToString(CultureInfo.InvariantCulture))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(expected);
			nested
				.Select(r => r.Key.ToString(CultureInfo.InvariantCulture) + ":" + r.M.ToString(CultureInfo.InvariantCulture))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void OuterJoinedDistinctComputedMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tp = db.CreateLocalTable(SetParent.Data);
			using var tc = db.CreateLocalTable(SetChild.Data);

			var d = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Distinct();

			var query = (
				from p in tp
				from x in d
					.Where(x => x.K == p.Id)
					.DefaultIfEmpty()
				select new { p.Id, x.K }
			);

			var result = query.ToList();

			result
				.OrderBy(r => r.Id)
				.Select(r => r.Id.ToString(CultureInfo.InvariantCulture) + ":" + r.K.ToString(CultureInfo.InvariantCulture))
				.ShouldBe(["1:1", "2:2", "3:3", "4:4"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctNestedComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { A = new { K = (c.Id - c.Id % 10) / 10 } })
				.Distinct()
				.Select(x => new { x.A.K, Kids = tc.Where(c => c.ParentId == x.A.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void OuterJoinedDistinctComputedMemberThenAssociation([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(SetParent.Data);
			using var tc = db.CreateLocalTable(SetChild.Data);

			var d = tc
				.Select(c => new SetKey { K = (c.Id - c.Id % 10) / 10 })
				.Distinct();

			var query = (
				from p in tp
				from x in d
					.Where(x => x.K == p.Id)
					.DefaultIfEmpty()
				select new { p.Id, Kids = x.Kids
					.Select(c => c.Id)
					.ToList() }
			);

			var result = query.ToList();

			Format(result, r => r.Id, r => r.Kids)
				.ShouldBe(AllKeys);
		}

		// A Select between the Distinct and the collection: CteUnion runs as one statement here.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenSelectThenCollection([DataSources] string context, [ValueSource(nameof(AllStrategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Distinct()
				.Select(x => new { K2 = x.K, K3 = x.K + 1 })
				.Select(y => new { y.K2, y.K3, Kids = tc.Where(c => c.ParentId == y.K2).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K2, r => r.Kids)
				.ShouldBe(AllKeys);
			result
				.All(r => r.K3 == r.K2 + 1)
				.ShouldBeTrue();
		}

		// Two collections over computed members: CteUnion runs here. The two collections are keyed differently
		// (K and K, P), so it hands over to KeyedQuery; what matters is that the rows stay the DISTINCT rows.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMembersThenTwoCollections([DataSources] string context, [ValueSource(nameof(AllStrategies))] EagerLoadingStrategy strategy)
		{
			// CteUnion falls back to KeyedQuery on Access, which has no CTEs.
			if (strategy != EagerLoadingStrategy.Default && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10, P = c.Id % 2 })
				.Distinct()
				.Select(x => new
				{
					x.K,
					x.P,
					Kids  = tc
						.Where(c => c.ParentId == x.K)
						.Select(c => c.Id)
						.ToList(),
					Kids2 = tc
						.Where(c => c.ParentId == x.K && c.Id % 2 == x.P)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			Format(result, r => r.K * 10 + r.P, r => r.Kids2)
				.ShouldBe(["10:10", "20:20", "21:21", "30:30,32", "31:31", "40:40,42", "41:41,43"]);
			result
				.All(r => r.Kids.Count == r.K)
				.ShouldBeTrue();
		}

		// A computed member read back above the DISTINCT is the column the DISTINCT list already has for it: the list
		// carries the value once, and the DISTINCT computes it once.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberIsListedOnce([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tp = db.CreateLocalTable(SetParent.Data);
			using var tc = db.CreateLocalTable(SetChild.Data);

			var doubled = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Distinct()
				.Select(x => x.K * 2);

			doubled
				.ToList()
				.OrderBy(k => k)
				.ShouldBe([2, 4, 6, 8]);
			DistinctColumnCounts(doubled)
				.ShouldAllBe(n => n == 1);

			var conditional = tc
				.Select(c => new { c.ParentId, K = c.Id == 10 ? (int?)null : (c.Id - c.Id % 10) / 10 })
				.Distinct()
				.Select(x => new { x.ParentId, K = x.K ?? 0 });

			conditional.ToList()
				.Select(r => r.ParentId.ToString(CultureInfo.InvariantCulture) + ":" + r.K.ToString(CultureInfo.InvariantCulture))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1:0", "2:2", "3:3", "4:4"]);
			DistinctColumnCounts(conditional)
				.ShouldAllBe(n => n == 2);

			var contained = tp
				.Where(p => tc.Select(c => new { K = (c.Id - c.Id % 20) / 20 }).Distinct().Select(x => x.K).Contains(p.Id))
				.Select(p => p.Id);

			contained
				.ToList()
				.OrderBy(id => id)
				.ShouldBe([1, 2]);
			DistinctColumnCounts(contained)
				.ShouldAllBe(n => n == 1);
		}

		// A value computed only from values the DISTINCT list holds as they are - the not-null test of a listed entity,
		// which the eager load of its association reads - is computed above the DISTINCT, not added to its list.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctEntityThenAssociationCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			if (strategy == EagerLoadingStrategy.KeyedQuery && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(SetParent.Data);
			using var tc = db.CreateLocalTable(SetChild.Data);

			var query = tc
				.LoadWith(c => c.Parent!.Children)
				.Select(c => new { Child = c, c.Parent })
				.Distinct();

			query.ToList()
				.Select(r => r.Child.Id.ToString(CultureInfo.InvariantCulture) + ":" + r.Parent!.Children.Count.ToString(CultureInfo.InvariantCulture))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(SetChild.Data.Select(c => c.Id.ToString(CultureInfo.InvariantCulture) + ":" + c.ParentId.ToString(CultureInfo.InvariantCulture)).OrderBy(s => s, StringComparer.Ordinal));

			// SetChild.Id, SetChild.ParentId, SetParent.Id
			DistinctColumnCounts(query)
				.ShouldAllBe(n => n == 3);
		}

		static int[] DistinctColumnCounts<T>(IQueryable<T> query)
		{
			return query
				.EnumQueries()
				.Where(q => q.Select.IsDistinct)
				.Select(q => q.Select.Columns.Count)
				.ToArray();
		}

		// A computed member that uses a parameter of a compiled query is its DISTINCT column too: the parameter is part
		// of the value, and the compiled query returns the rows the same query returns when it is not compiled.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void CompiledDistinctComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(AllStrategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var query = CompiledQuery.Compile((IDataContext dc, int divisor) => dc.GetTable<SetChild>()
				.Select(c => new { K = (c.Id - c.Id % divisor) / divisor })
				.Distinct()
				.Select(x => new { x.K, Kids = dc.GetTable<SetChild>().Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() }));

			Format(query(db, 10).ToList(), r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
			Format(query(db, 20).ToList(), r => r.K, r => r.Kids)
				.ShouldBe(["0:", "1:10", "2:20,21"]);
		}

		// A correlated aggregate as the computed member: its lambda is part of the value. Two parents count the same.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsRequiresCorrelatedSubquery]
		public void DistinctCorrelatedAggregateMemberThenCollection([DataSources] string context, [ValueSource(nameof(AllStrategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(SetParent.Data);
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { N = tp.Count(p => p.Id * 2 <= c.ParentId) })
				.Distinct()
				.Select(x => new { x.N, Kids = tc.Where(c => c.ParentId == x.N).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.N, r => r.Kids)
				.ShouldBe(["0:", "1:10", "2:20,21"]);
		}

		// A DISTINCT over a computed member of another DISTINCT: each level reads the values of the level below from
		// its list.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void TwoDistinctLevelsThenCollection([DataSources] string context, [ValueSource(nameof(AllStrategies))] EagerLoadingStrategy strategy)
		{
			// CteUnion falls back to KeyedQuery on Access, which has no CTEs.
			if (strategy != EagerLoadingStrategy.Default && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10, M = c.Id % 2 })
				.Distinct()
				.Select(x => new { K2 = (x.K - x.K % 2) / 2 })
				.Distinct()
				.Select(x => new { x.K2, Kids = tc.Where(c => (c.ParentId - c.ParentId % 2) / 2 == x.K2).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K2, r => r.Kids)
				.ShouldBe(["0:10", "1:20,21,30,31,32", "2:40,41,42,43"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenOrderByThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Distinct()
				.OrderBy(x => x.K)
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
		}

		// The same with CteUnion, which builds the parent rows as a CTE and keeps the ordering in it: the ordering is
		// rebuilt there from the operands of the computed member, and the operand joins the DISTINCT list.
		// The member stays the bare c.Id / 10 here: the ordering is rebuilt from that form, not from the one with the
		// remainder taken off. Where the division is exact (see the note above AllKeys), the rows are wrong for that
		// reason too. Access, SQL CE, Sybase, MySQL 5.7 and Firebird before 3.0 are out: they have no CTEs, so they run the
		// KeyedQuery fallback, which the test above covers.
		[Test]
		[ActiveIssue(Details = "CteUnion: an ordering over a computed DISTINCT member is rebuilt from its operands in the parent CTE", ErrorType = typeof(ShouldAssertException))]
		public void DistinctComputedMemberThenOrderByThenCollectionCteUnion(
			[DataSources(TestProvName.AllAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = c.Id / 10 })
				.Distinct()
				.OrderBy(x => x.K)
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
		}

		// The other set-semantic operators already read the key from their own output; these keep them to it.

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void UnionComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Union(tc.Select(c => new { K = c.ParentId }))
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		public void ExceptComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Except(tc.Where(c => c.ParentId == 1).Select(c => new { K = c.ParentId }))
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(["2:20,21", "3:30,31,32", "4:40,41,42,43"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		public void IntersectComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.Select(c => new { K = (c.Id - c.Id % 10) / 10 })
				.Intersect(tc.Where(c => c.ParentId != 1).Select(c => new { K = c.ParentId }))
				.Select(x => new { x.K, Kids = tc.Where(c => c.ParentId == x.K).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(["2:20,21", "3:30,31,32", "4:40,41,42,43"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void GroupByComputedKeyThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tc = db.CreateLocalTable(SetChild.Data);

			var result = tc
				.GroupBy(c => (c.Id - c.Id % 10) / 10)
				.Select(g => new { K = g.Key, Kids = tc.Where(c => c.ParentId == g.Key).Select(c => c.Id).ToList() })
				.ToList();

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(AllKeys);
		}

		// The ON list of a DISTINCT ON defines its rows, not the select list: the values of its rows are read as from
		// any other subquery, and the association of the entity it keeps still loads.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctOnComputedKeyThenLoadWith([IncludeDataSources(true, TestProvName.AllPostgreSQL, ProviderName.DuckDB)] string context, [ValueSource(nameof(AllStrategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { Child = c, K = (c.ChildID - c.ChildID % 10) / 10 })
				.OrderBy(x => x.Child.ChildID)
				.DistinctBy(x => x.K)
				.LoadWith(x => x.Child.Parent);

			var result = query
				.ToList()
				.Select(r => $"{r.K}:{r.Child.ChildID}:{r.Child.Parent?.ParentID}")
				.OrderBy(s => s, StringComparer.Ordinal)
				.ToArray();

			// An explicit expected side: the loaded Parent is read through a navigation.
			var expected = Child
				.GroupBy(c => c.ParentID)
				.Select(g => g.Min(c => c.ChildID))
				.Select(id => $"{id / 10}:{id}:{id / 10}")
				.OrderBy(s => s, StringComparer.Ordinal)
				.ToArray();

			result.ShouldBe(expected);
		}

		// The value of a scalar subquery is computed even when the subquery selects a plain column: it is the DISTINCT
		// column, not a value rebuilt from the column the subquery is correlated by.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsRequiresCorrelatedSubquery]
		public void DistinctScalarSubqueryMemberThenCollection([DataSources] string context, [ValueSource(nameof(AllStrategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new
				{
					F = db.Parent
						.Where(p => p.ParentID == c.ParentID)
						.Select(p => p.Value1)
						.FirstOrDefault(),
				})
				.Distinct()
				.Select(x => new
				{
					x.F,
					Kids = db.Parent
						.Where(p => p.Value1 == x.F)
						.Select(p => p.ParentID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsRequiresCorrelatedSubquery]
		public void OuterJoinedDistinctScalarSubqueryMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db.Child
					.Select(c => new
					{
						F = db.Parent
							.Where(k => k.ParentID == c.ParentID)
							.Select(k => k.Value1)
							.FirstOrDefault(),
					})
					.Distinct()
					.Where(x => x.F == p.Value1)
					.DefaultIfEmpty()
				select new { p.ParentID, x!.F };

			AssertQuery(query);
		}
	}
}
