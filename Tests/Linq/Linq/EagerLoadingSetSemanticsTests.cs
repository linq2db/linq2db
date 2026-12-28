using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	// An eager-loaded collection is matched to its parent row by a key that the loader reads from the parent query.
	// When the parent row comes out of an operator with set semantics (Distinct, Union, Except, Intersect, GroupBy),
	// the key must be one of the values that operator produces: a column added below it changes which rows it keeps.
	// A computed member (ChildID / 10) is where this goes wrong, because its operands are not the projected value.
	//
	// The shared Child rows satisfy ChildID / 10 == ParentID. The divisions below take the remainder off first,
	// (c.ChildID - c.ChildID % 10) / 10: C# truncates an integer division, but Oracle, MySQL, Access, ClickHouse,
	// Informix and SAP HANA divide exactly, so a bare ChildID / 10 gives each child a value of its own there and the
	// DISTINCT keeps every row.
	[TestFixture]
	public class EagerLoadingSetSemanticsTests : TestBase
	{
		static readonly EagerLoadingStrategy[] Strategies = [EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion];

		sealed class SetValue
		{
			public int M { get; set; }
		}

		readonly struct SetPair<TKey,TValue>
		{
			public SetPair(TKey key, TValue value)
			{
				Key   = key;
				Value = value;
			}

			public readonly TKey   Key;
			public readonly TValue Value;
		}

		// A row with an association from a computed key: the shared models have none.
		sealed class SetKey
		{
			public int K { get; set; }

			[Association(ThisKey = nameof(K), OtherKey = nameof(Model.Child.ParentID))]
			public List<Child> Kids { get; set; } = null!;
		}

		static string[] Format<T>(IEnumerable<T> rows, Func<T,int> key, Func<T,IEnumerable<int>> kids)
		{
			return rows
				.Select(r => key(r).ToString(CultureInfo.InvariantCulture) + ":" + string.Join(",", kids(r).OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ToArray();
		}

		// The SELECTs of the statement a query runs as (the main query of an eager load).
		static int SelectCount<T>(IQueryable<T> query)
		{
			var sql = query
				.ToSqlQuery()
				.Sql;

			return sql
				.Split(["SELECT"], StringSplitOptions.None)
				.Length - 1;
		}

		static int[] DistinctColumnCounts<T>(IQueryable<T> query)
		{
			var counts = query
				.EnumQueries()
				.Where(q => q.Select.IsDistinct)
				.Select(q => q.Select.Columns.Count)
				.ToArray();

			counts.ShouldNotBeEmpty();

			return counts;
		}

		// CteUnion falls back to KeyedQuery on Access, which has no CTEs.
		static void IgnoreKeyedStrategyOnAccess(string context, EagerLoadingStrategy strategy)
		{
			if (strategy != EagerLoadingStrategy.Default && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct()
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctPlainColumnThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = c.ParentID })
				.Distinct()
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctTwoComputedMembersThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10, Odd = c.ChildID % 2 })
				.Distinct()
				.Select(x => new
				{
					x.K,
					x.Odd,
					Kids = db.Child
						.Where(c => c.ParentID == x.K && c.ChildID % 2 == x.Odd)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctConditionalMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = c.ChildID > 35 ? 3 : c.ParentID })
				.Distinct()
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenOrderedTakeThenCollection([DataSources] string context, [Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			AssertDistinctComputedMemberThenOrderedTakeThenCollection(context, strategy);
		}

		// The same with CteUnion, which reads the parent CTE twice.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ActiveIssue(6523, Configuration = TestProvName.AllInformix, Details = "A CTE with a parameterized FIRST fails when it is read twice", ErrorMessage = "07001")]
		public void DistinctComputedMemberThenOrderedTakeThenCollectionCteUnion([DataSources] string context)
		{
			AssertDistinctComputedMemberThenOrderedTakeThenCollection(context, EagerLoadingStrategy.CteUnion);
		}

		void AssertDistinctComputedMemberThenOrderedTakeThenCollection(string context, EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct()
				.OrderBy(x => x.K)
				.Take(3)
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenAssociation([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var result = db.Child
				.Select(c => new SetKey { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct()
				.Select(x => new
				{
					x.K,
					Kids = x.Kids
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToList();

			// An explicit expected side: the collection is read through a navigation.
			var expected = Format(
				Child.GroupBy(c => c.ParentID),
				g => g.Key,
				g => g.Select(c => c.ChildID));

			Format(result, r => r.K, r => r.Kids)
				.ShouldBe(expected);
		}

		// The child-level Distinct is correlated to the parent through a column it does not project, so it needs an
		// APPLY / LATERAL join: SQLite refuses the query with "Provider does not support correlated subqueries".
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenCollectionInChild([IncludeDataSources(true, TestProvName.WithApplyJoin)] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
						.Distinct()
						.Select(x => new
						{
							x.K,
							Grand = db.GrandChild
								.Where(g => g.ParentID == x.K)
								.Select(g => g.GrandChildID!.Value)
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			var formatted = result
				.OrderBy(r => r.ParentID)
				.Select(r => r.ParentID.ToString(CultureInfo.InvariantCulture) + "=" + string.Join(";", Format(r.Children, c => c.K, c => c.Grand)))
				.ToArray();

			// An explicit expected side: AssertQuery does not compare a nested collection of collections by its items.
			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => p.ParentID.ToString(CultureInfo.InvariantCulture) + "=" + string.Join(";", Format(
					Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID / 10)
						.Distinct(),
					k => k,
					k => GrandChild
						.Where(g => g.ParentID == k)
						.Select(g => g.GrandChildID!.Value))))
				.ToArray();

			formatted.ShouldBe(expected);
		}

		// The same boundary without eager loading: a computed value read back from a DISTINCT row through a nested
		// object, a constructor, or an outer join must be the DISTINCT column, not its operands.

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctNestedComputedMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Select(c => new { A = new { K = (c.ChildID - c.ChildID % 10) / 10 } })
				.Distinct()
				.Select(x => new { x.A.K });

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctPlainAndNestedComputedMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var anonymous = db.Child
				.Select(c => new { Key = c.ParentID, Detail = new { M = c.ChildID % 2 } })
				.Distinct()
				.Select(e => new { e.Key, e.Detail.M });

			AssertQuery(anonymous);

			var constructed = db.Child
				.Select(c => new SetPair<int,int>(c.ParentID, c.ChildID % 2))
				.Distinct()
				.Select(e => new { e.Key, M = e.Value });

			AssertQuery(constructed);

			var nested = db.Child
				.Select(c => new SetPair<int,SetValue>(c.ParentID, new SetValue { M = c.ChildID % 2 }))
				.Distinct()
				.Select(e => new { e.Key, e.Value.M })
				.ToList();

			// An explicit expected side: in memory, Distinct compares the SetValue class by reference and keeps every row.
			var expected = Child
				.Select(c => new { Key = c.ParentID, M = c.ChildID % 2 })
				.Distinct()
				.Select(r => $"{r.Key}:{r.M}")
				.OrderBy(s => s, StringComparer.Ordinal);

			nested
				.Select(r => $"{r.Key}:{r.M}")
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void OuterJoinedDistinctComputedMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var distinct = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct();

			var query =
				from p in db.Parent
				from x in distinct
					.Where(x => x.K == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, K = (int?)x!.K };

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctNestedComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { A = new { K = (c.ChildID - c.ChildID % 10) / 10 } })
				.Distinct()
				.Select(x => new
				{
					x.A.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.A.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void OuterJoinedDistinctComputedMemberThenAssociation([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var distinct = db.Child
				.Select(c => new SetKey { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct();

			var query =
				from p in db.Parent
				from x in distinct
					.Where(x => x.K == p.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Kids = x!.Kids
						.Select(c => c.ChildID)
						.ToList(),
				};

			var result = query.ToList();

			// An explicit expected side: the collection is read through a navigation.
			var expected = Format(
				Parent,
				p => p.ParentID,
				p => Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID));

			Format(result, r => r.ParentID, r => r.Kids)
				.ShouldBe(expected);
		}

		// A Select between the Distinct and the collection: CteUnion runs as one statement here.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenSelectThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct()
				.Select(x => new { K2 = x.K, K3 = x.K + 1 })
				.Select(y => new
				{
					y.K2,
					y.K3,
					Kids = db.Child
						.Where(c => c.ParentID == y.K2)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		// Two collections over computed members. Under CteUnion the two collections are keyed differently (K and K, P),
		// so it hands over to KeyedQuery; what matters is that the rows stay the DISTINCT rows.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMembersThenTwoCollections([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10, P = c.ChildID % 2 })
				.Distinct()
				.Select(x => new
				{
					x.K,
					x.P,
					Kids  = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
					Kids2 = db.Child
						.Where(c => c.ParentID == x.K && c.ChildID % 2 == x.P)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		// A computed member read back above the DISTINCT is the column the DISTINCT list already has for it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberIsListedOnce([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var doubled = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct()
				.Select(x => x.K * 2);

			AssertQuery(doubled);
			DistinctColumnCounts(doubled)
				.ShouldAllBe(n => n == 1);

			var conditional = db.Child
				.Select(c => new { c.ParentID, K = c.ChildID == 11 ? (int?)null : (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct()
				.Select(x => new { x.ParentID, K = x.K ?? 0 });

			AssertQuery(conditional);
			DistinctColumnCounts(conditional)
				.ShouldAllBe(n => n == 2);

			var contained = db.Parent
				.Where(p => db.Child
					.Select(c => new { K = (c.ChildID - c.ChildID % 20) / 20 })
					.Distinct()
					.Select(x => x.K)
					.Contains(p.ParentID))
				.Select(p => p.ParentID);

			AssertQuery(contained);

			// YDB moves the subquery into a CTE, which the queries of the statement do not include.
			if (!context.IsAnyOf(TestProvName.AllYdb))
			{
				DistinctColumnCounts(contained)
					.ShouldAllBe(n => n == 1);
			}
		}

		// An aggregate over a DISTINCT row that is a single computed value reads the one column of the row.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedScalarThenAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Select(c => (c.ChildID - c.ChildID % 10) / 10)
				.Distinct();

			query
				.Sum()
				.ShouldBe(Child
					.Select(c => c.ParentID)
					.Distinct()
					.Sum());

			var distinct = (SelectQuery)query
				.GetSelectQuery(q => q.Sum())
				.From.Tables[0].Source;

			distinct.Select.IsDistinct.ShouldBeTrue();
			distinct.Select.Columns.Count.ShouldBe(1);
		}

		// A computed member of an outer-joined row in a DISTINCT row is listed once, whether it is read as a value or
		// tested for null.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void OuterJoinedComputedRowDistinctListsValueOnce([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var rows =
				from c in db.Child
				from v in db.Parent
					.Where(p => p.ParentID == c.ParentID + 1)
					.Select(p => new { W = p.ParentID * 10 })
					.DefaultIfEmpty()
				select new { c.ParentID, V = v };

			var query = rows
				.Distinct()
				.Select(x => new { x.ParentID, W = x.V == null ? -1 : x.V.W });

			AssertQuery(query);
			DistinctColumnCounts(query)
				.ShouldBe([2]);
		}

		// Two members of a DISTINCT row with the same computed value are one column of its list, whether both are read
		// above the DISTINCT or only one of them.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctEqualComputedMembersListedOnce([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var rows = db.Child
				.Select(c => new
				{
					A = (c.ChildID - c.ChildID % 10) / 10,
					B = (c.ChildID - c.ChildID % 10) / 10,
					M = c.ChildID % 2,
				})
				.Distinct();

			var both = rows
				.Select(x => new { x.A, x.B, x.M });

			AssertQuery(both);
			DistinctColumnCounts(both)
				.ShouldBe([2]);

			var second = rows
				.Select(x => new { x.B, x.M });

			AssertQuery(second);
			DistinctColumnCounts(second)
				.ShouldBe([2]);
		}

		// The same for two members of an outer-joined row: the second is read from the column of the first.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void OuterJoinedRowEqualComputedMembersListedOnce([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var rows =
				from c in db.Child
				from v in db.Parent
					.Where(p => p.ParentID == c.ParentID + 1)
					.Select(p => new { W = p.ParentID * 10, Z = p.ParentID + 100, W2 = p.ParentID * 10 })
					.DefaultIfEmpty()
				select new { c.ParentID, V = v };

			var query = rows
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					W  = x.V == null ? -1 : x.V.W,
					Z  = x.V == null ? -1 : x.V.Z,
					W2 = x.V == null ? -1 : x.V.W2,
				});

			AssertQuery(query);
			DistinctColumnCounts(query)
				.ShouldBe([3]);
		}

		// A computed member of an outer-joined row that keys a collection is read from its DISTINCT column, not computed
		// again from its operand beside it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void OuterJoinedComputedRowKeysCollectionListsValueOnce([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var rows =
				from c in db.Child
				from v in db.Parent
					.Where(p => p.ParentID == c.ParentID + 1)
					.Select(p => new { W = p.ParentID * 10 })
					.DefaultIfEmpty()
				select new { c.ParentID, V = v };

			var query = rows
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(k => k.ParentID * 10 == (x.V == null ? -1 : x.V.W))
						.Select(k => k.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);
			DistinctColumnCounts(query)
				.ShouldBe([2]);
		}

		// A computed member of an outer-joined row that the row reads under two names (as itself and inside another
		// member) is computed once in the joined query.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ActiveIssue(6717, Configuration = TestProvName.AllMySql57, ErrorMessage = "{ ParentID = 2, Has = True, W = 30, W2 = 30 } <> { ParentID = 2, Has = False, W = -1, W2 = 30 }")]
		[ActiveIssue(6534, Configuration = TestProvName.AllOracle11, ErrorMessage = "<> { ParentID = 7, Has = True, W = , W2 =  }")]
		[ActiveIssue(6534, Configuration = TestProvName.AllNativeAccess, ErrorMessage = "{ ParentID = 1, Has = True, W = , W2 =  } <> { ParentID = 1, Has = False, W = -1, W2 = -5 }")]
		public void OuterJoinedMemberUnderTwoNamesComputedOnce([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var rows =
				from c in db.Child
				from v in db.Parent
					.Where(p => p.ParentID == c.ParentID + 1)
					.Select(p => new { W = p.Value1 * 10 })
					.DefaultIfEmpty()
				select new { c.ParentID, V = v, W2 = v == null ? (int?)-5 : v.W };

			var query = rows
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Has = x.V != null,
					W   = x.V == null ? -1 : x.V.W,
					x.W2,
				});

			AssertQuery(query);

			query
				.EnumQueries()
				.ShouldAllBe(q => q.Select.Columns
					.Select(c => c.Expression)
					.Distinct(ISqlExpressionEqualityComparer.Instance)
					.Count() == q.Select.Columns.Count);
		}

		// A computed member of a joined row that keys a collection is read from its DISTINCT column; its operand is not
		// listed. The member is not a function of the row's other values, so listing the operand changes the rows.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void JoinedRowComputedMemberKeysCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var rows =
				from p in db.Parent
				from v in db.Child
					.Where(k => k.ParentID == p.ParentID)
					.Select(k => new { W = k.ChildID % 2 })
				select new { p.ParentID, V = v };

			var query = rows
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(k => k.ParentID == x.ParentID && k.ChildID % 2 == x.V.W)
						.Select(k => k.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);
		}

		// A member of a value of the DISTINCT row (the Length of a listed string) is computed over the value's column
		// above the DISTINCT, not listed as one more column: in a projection, a filter, an ordering and a grouping, and
		// over an entity row.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctValueMemberComputedOverItsColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var rows = db.Person
				.Select(p => new { p.ID, p.LastName })
				.Distinct();

			var projected = rows
				.Select(x => new { x.ID, L = x.LastName.Length });

			AssertQuery(projected);
			DistinctColumnCounts(projected)
				.ShouldBe([2]);

			var filtered = rows
				.Where(x => x.LastName.Length > 4)
				.Select(x => x.ID);

			AssertQuery(filtered);
			DistinctColumnCounts(filtered)
				.ShouldBe([2]);

			var ordered = rows
				.OrderBy(x => x.LastName.Length)
				.ThenBy(x => x.ID)
				.Select(x => x.ID);

			AssertQuery(ordered);
			DistinctColumnCounts(ordered)
				.ShouldBe([2]);

			var grouped = rows
				.GroupBy(x => x.LastName.Length)
				.Select(g => new { g.Key, Count = g.Count() });

			AssertQuery(grouped);
			DistinctColumnCounts(grouped)
				.ShouldBe([2]);

			var entity = db.Person
				.Distinct()
				.Select(p => new { p.ID, L = p.FirstName.Length });

			AssertQuery(entity);
			DistinctColumnCounts(entity)
				.ShouldBe(DistinctColumnCounts(db.Person.Distinct()));
		}

		// The same for the members of a listed date, and for the Length of a computed member: it is computed over the
		// member's column, not from the member's operands.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctValueMemberOfDateAndComputedMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var dates = db.Types
				.Select(t => new { t.ID, t.DateTimeValue })
				.Distinct()
				.Select(x => new { x.ID, Year = x.DateTimeValue.Year, Day = x.DateTimeValue.Day });

			AssertQuery(dates);
			DistinctColumnCounts(dates)
				.ShouldBe([2]);

			var computed = db.Person
				.Select(p => new { p.ID, S = p.FirstName + "x" })
				.Distinct()
				.Select(x => new { x.ID, L = x.S.Length });

			AssertQuery(computed);
			DistinctColumnCounts(computed)
				.ShouldBe([2]);
		}

		[Table]
		sealed class PaddedValue
		{
			[PrimaryKey                            ] public int    Id    { get; set; }
			[Column(Length = 10, CanBeNull = false)] public string Value { get; set; } = null!;
		}

		// Reading a member of a listed value keeps the rows the DISTINCT keeps, also where the database compares two
		// values as equal that the member tells apart (trailing spaces on SQL Server).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctValueMemberKeepsTheDistinctRows([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new PaddedValue { Id = 1, Value = "a"  },
				new PaddedValue { Id = 2, Value = "a " },
				new PaddedValue { Id = 3, Value = "b"  },
			});

			var rows = table
				.Select(r => new { r.Value })
				.Distinct();

			var count = rows.ToList().Count;

			rows
				.Select(x => x.Value.Length)
				.ToList()
				.Count
				.ShouldBe(count);

			rows
				.Where(x => x.Value.Length > 0)
				.ToList()
				.Count
				.ShouldBe(count);
		}

		// A member of a value of a DISTINCT row whose source is a set operation is computed over the value's column too:
		// in a projection and a filter, over a computed value of the branches, and over an entity row.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctOverSetOperationValueMemberComputedOverItsColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var concat = db.Person
				.Select(p => new { S = p.LastName })
				.Concat(db.Person.Select(p => new { S = p.FirstName }))
				.Distinct()
				.Select(x => x.S.Length);

			AssertQuery(concat);
			DistinctColumnCounts(concat)
				.ShouldBe([1]);

			var union = db.Person
				.Select(p => new { S = p.LastName + "x" })
				.Union(db.Person.Select(p => new { S = p.FirstName + "y" }))
				.Distinct()
				.Where(x => x.S.Length > 4);

			AssertQuery(union);
			DistinctColumnCounts(union)
				.ShouldBe([1]);

			var entities = db.Person
				.Concat(db.Person)
				.Distinct()
				.Select(p => new { p.ID, L = p.LastName.Length });

			var entityRows = db.Person
				.Concat(db.Person)
				.Distinct();

			AssertQuery(entities);
			DistinctColumnCounts(entities)
				.ShouldBe(DistinctColumnCounts(entityRows));
		}

		// The same keeps the rows the DISTINCT keeps where the database compares two values as equal that the member
		// tells apart (trailing spaces on SQL Server).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctOverSetOperationValueMemberKeepsTheDistinctRows([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new PaddedValue { Id = 1, Value = "a"  },
				new PaddedValue { Id = 2, Value = "a " },
			});

			var rows = table
				.Where(r => r.Id == 1)
				.Select(r => new { r.Value })
				.Concat(table
					.Where(r => r.Id == 2)
					.Select(r => new { r.Value }))
				.Distinct();

			var count = rows.ToList().Count;

			rows
				.Select(x => x.Value.Length)
				.ToList()
				.Count
				.ShouldBe(count);
		}

		// A member of a value of a DISTINCT row over a set operation keys a collection: the key is the member, computed
		// above the DISTINCT, and the DISTINCT lists the value alone.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctOverSetOperationValueMemberKeysCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Person
				.Select(p => new { S = p.LastName })
				.Concat(db.Person.Select(p => new { S = p.FirstName }))
				.Distinct()
				.Select(x => new
				{
					x.S,
					Kids = db.Child
						.Where(c => c.ParentID == x.S.Length)
						.Select(c => c.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);
			DistinctColumnCounts(query)
				.ShouldBe([1]);
		}

		// A value of a DISTINCT row over a set operation keys a collection beside a value of a nested object: each is read
		// from its one column, which the main query reads too, and the DISTINCT is not wrapped to list them twice.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctOverSetOperationValuesKeyCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var first =
				from p in db.Parent
				from v in db.Child
					.Where(k => k.ParentID == p.ParentID)
					.Select(k => new { W = k.ChildID % 2 })
				select new { p.ParentID, V = v };

			var second =
				from p in db.Parent
				from v in db.Child
					.Where(k => k.ParentID == p.ParentID)
					.Select(k => new { W = k.ChildID % 3 })
				select new { p.ParentID, V = v };

			var query = first
				.Concat(second)
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					x.V.W,
					Kids = db.Child
						.Where(k => k.ParentID == x.ParentID && k.ChildID % 5 == x.V.W)
						.Select(k => k.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);

			// The main query reads the rows as the query without the collection reads them.
			if (strategy != EagerLoadingStrategy.CteUnion)
			{
				var rows = first
					.Concat(second)
					.Distinct()
					.Select(x => new { x.ParentID, x.V.W });

				SelectCount(query)
					.ShouldBe(SelectCount(rows));
			}
		}

		// A detail query that reads a member of a computed value of its DISTINCT parent row (the Length of a computed
		// string), in its projection and in its filter.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedValueMemberInDetailQuery([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var rows = db.Parent
				.Select(p => new { p.ParentID, S = "p" + p.ParentID })
				.Distinct();

			var projected = rows
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID)
						.Select(c => c.ChildID + x.S.Length)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(projected);

			var filtered = rows
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID && c.ChildID > x.S.Length)
						.Select(c => c.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(filtered);
		}

		// A detail query that reads the Value of a computed nullable DISTINCT value behind its HasValue test: a parent row
		// without a value fails neither the keyed strategies, which read the parent's values as keys, nor the CTE field
		// that carries the value.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedNullableValueGuardedInDetailQuery([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var computed = db.Parent
				.Select(p => new { p.ParentID, V = p.Value1 * 2 })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID && x.V.HasValue && c.ChildID % 10 <= x.V.Value)
						.Select(c => c.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(computed);

			var concat = db.Parent
				.Select(p => new { p.ParentID, V = p.Value1 })
				.Concat(db.Parent.Select(p => new { p.ParentID, V = p.Value1 * 2 }))
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID && x.V.HasValue && c.ChildID % 10 <= x.V.Value)
						.Select(c => c.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(concat);
		}

		// A nested collection that reads the Value of a computed nullable DISTINCT value - behind its HasValue test or over
		// rows filtered to a value - runs as one CteUnion statement, rather than as a query per collection: the keys of
		// both levels are the nullable value.
		// The statement count is a check of the plan: SQLite, PostgreSQL and SQL Server run this shape with CteUnion as one
		// statement (they have the CTEs and window functions it needs, and no column limit applies). The rows of nullable
		// values in detail queries are checked on every provider by the tests around this one.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedNullableValueInNestedDetailKeepsCteUnion(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer2008Plus)] string context,
			[Values] bool guarded)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			if (guarded)
			{
				var query = db.Parent
					.Select(p => new { p.ParentID, V = p.Value1 * 2 })
					.Distinct()
					.Select(x => new
					{
						x.ParentID,
						Kids = db.Child
							.Where(c => c.ParentID == x.ParentID)
							.Select(c => new
							{
								c.ChildID,
								Grand = db.GrandChild
									.Where(g => g.ChildID == c.ChildID && x.V.HasValue && g.GrandChildID % 10 <= x.V.Value)
									.Select(g => g.GrandChildID)
									.OrderBy(i => i)
									.ToList(),
							})
							.OrderBy(k => k.ChildID)
							.ToList(),
					});

				AssertQuery(query);
			}
			else
			{
				var query = db.Parent
					.Where(p => p.Value1 != null)
					.Select(p => new { p.ParentID, V = p.Value1 * 2 })
					.Distinct()
					.Select(x => new
					{
						x.ParentID,
						Kids = db.Child
							.Where(c => c.ParentID == x.ParentID)
							.Select(c => new
							{
								c.ChildID,
								Grand = db.GrandChild
									.Where(g => g.ChildID == c.ChildID && g.GrandChildID % 10 <= x.V!.Value)
									.Select(g => g.GrandChildID)
									.OrderBy(i => i)
									.ToList(),
							})
							.OrderBy(k => k.ChildID)
							.ToList(),
					});

				AssertQuery(query);
			}

			GetCurrentBaselines()
				.ShouldContain("WITH", Exactly.Once());
		}

		// The Value of a nullable column of the nested collection's own parent row is not a key of the root: the nested
		// branch keys by the Value, as its parent branch keys by the root's column, and the query stays one CteUnion
		// statement. SQLite, PostgreSQL and SQL Server run it as one statement, as the test above.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void NullableParentColumnInNestedDetailKeepsCteUnion(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Grands = db.GrandChild
						.Where(g => g.ParentID == p.ParentID && g.ChildID != null)
						.Select(g => new
						{
							g.GrandChildID,
							Kids = db.Child
								.Where(c => c.ChildID == g.ChildID!.Value)
								.Select(c => c.ParentID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(g => g.GrandChildID)
						.ToList(),
				});

			AssertQuery(query);

			GetCurrentBaselines()
				.ShouldContain("WITH", Exactly.Once());
		}

		// Outside DISTINCT the same holds: a detail query that reads the Value of a nullable grouping key behind its
		// HasValue test keys by the nullable key, so a group without a key fails neither the keyed strategies nor the
		// CTE field that carries the key.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void GroupByNullableKeyGuardedInDetailQuery([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Parent
				.GroupBy(p => p.Value1)
				.Select(g => new
				{
					g.Key,
					Kids = db.Child
						.Where(c => g.Key.HasValue && c.ParentID == g.Key.Value)
						.Select(c => c.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);
		}

		// The HasValue test of a plain nullable DISTINCT value in a detail query is the detail query's own: the parent rows
		// are read as without the collection, not with the test as one more value beside the value it tests.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctNullableValueTestedInDetailQuery([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var rows = db.Parent
				.Select(p => new { p.ParentID, V = p.Value1 })
				.Distinct();

			var query = rows
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID && x.V.HasValue && c.ChildID % 10 <= x.V.Value)
						.Select(c => c.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);

			if (strategy != EagerLoadingStrategy.CteUnion)
			{
				SelectCount(query)
					.ShouldBe(SelectCount(rows));
			}
		}

		// The same for a member of a plain value: the detail query's ordering is computed over the parent's column, not
		// over the field the value comes from below the DISTINCT.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctPlainValueMemberInDetailQuery([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Person
				.Select(p => new { p.ID, p.LastName })
				.Distinct()
				.Select(x => new
				{
					x.ID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ID)
						.Select(c => c.ChildID + x.LastName.Length)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);
		}

		// A member of a computed value that reads only listed integer columns is computed above the DISTINCT from those
		// columns: the value is one per distinct row, so it is not listed.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctValueMemberOverListedIntegersIsComputedAbove([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new { p.ParentID, S = "p" + p.ParentID })
				.Distinct()
				.Select(x => new { x.ParentID, L = x.S.Length });

			AssertQuery(query);

			DistinctColumnCounts(query)
				.ShouldBe([1]);
		}

		[Sql.Expression(ProviderName.SQLite, "(ABS(RANDOM()) % 1000)", ServerSideOnly = true, IsPure = false)]
		[Sql.Expression(ProviderName.PostgreSQL, "CAST(floor(random() * 1000) AS int)", ServerSideOnly = true, IsPure = false)]
		[Sql.Expression(ProviderName.SqlServer, "(ABS(CHECKSUM(NEWID())) % 1000)", ServerSideOnly = true, IsPure = false)]
		static int RandomBelow1000()
		{
			throw new InvalidOperationException();
		}

		// A value that holds a function that is not pure is not computed again for its member: the member is the member
		// of the row's own value.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctNotPureValueMemberMatchesTheValue([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var rows = db.Child
				.Select(c => new { c.ParentID, V = "r" + RandomBelow1000() + "-" + c.ParentID })
				.Distinct()
				.Select(x => new { x.ParentID, x.V, L = x.V.Length })
				.ToList();

			rows.ShouldNotBeEmpty();

			rows
				.Count(r => r.L != r.V.Length)
				.ShouldBe(0);
		}

		// KeyedQuery reads the keys with the parent rows and passes them to the detail query: a key that is a member of a
		// computed DISTINCT value does not make the detail query run the DISTINCT again.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedValueMemberKeysKeyedDetailQuery([DataSources] string context)
		{
			IgnoreKeyedStrategyOnAccess(context, EagerLoadingStrategy.KeyedQuery);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var query = db.Parent
				.Select(p => new { p.ParentID, S = "p" + p.ParentID })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID && c.ChildID > x.S.Length)
						.Select(c => c.ChildID)
						.OrderBy(i => i)
						.ToList(),
				});

			AssertQuery(query);

			GetCurrentBaselines()
				.ShouldContain("DISTINCT", Exactly.Once());
		}

		// A window-function value of a DISTINCT row that keys a collection is listed once: the key reads the value's
		// column.
		// Window functions: the providers outside WithWindowFunctions, SQLite and DuckDB have none (MySQL 5.7 refuses the
		// query).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctWindowValueKeysCollectionListedOnce(
			[IncludeDataSources(true, TestProvName.WithWindowFunctions, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Select(c => new { R = Sql.Window.RowNumber(w => w.PartitionBy(c.ParentID).OrderBy(c.ChildID)) })
				.Distinct()
				.Select(x => new
				{
					x.R,
					Kids = db.Child
						.Where(k => k.ParentID == x.R)
						.Select(k => k.ChildID)
						.ToList(),
				});

			var numbers = Child
				.GroupBy(c => c.ParentID)
				.SelectMany(g => Enumerable.Range(1, g.Count()))
				.Distinct();

			var expected = Format(
				numbers,
				r => r,
				r => Child
					.Where(k => k.ParentID == r)
					.Select(k => k.ChildID));

			Format(query.ToList(), r => (int)r.R, r => r.Kids)
				.ShouldBe(expected);

			DistinctColumnCounts(query)
				.ShouldBe([1]);
		}

		// LoadWith over a member of an EXCEPT or INTERSECT row, where the operation is emulated with a DISTINCT: the
		// member is looked up in the row the DISTINCT reads.
		// SQL CE, MySQL 5.7, Firebird, Sybase and native Access emulate the two operations. On the other providers they
		// are native, there is no DISTINCT row, and the same query throws "is not an association" on master too, from the
		// set operation itself. YDB emulates them with a correlated subquery, which it does not support: the operation
		// throws there without the load.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void LoadWithOverMemberOfEmulatedSetOperation(
			[IncludeDataSources(TestProvName.AllSqlCe, TestProvName.AllMySql57, TestProvName.AllFirebird, TestProvName.AllSybase, TestProvName.AllNativeAccess)] string context,
			[Values] bool intersect)
		{
			using var db = GetDataContext(context);

			var first = db.Child
				.Select(c => new { Child = c, K = c.ChildID % 2 });

			var second = db.Child
				.Where(c => c.ParentID == 1)
				.Select(c => new { Child = c, K = c.ChildID % 2 });

			var query = intersect ? first.Intersect(second) : first.Except(second);

			var result = query
				.LoadWith(x => x.Child.Parent)
				.ToList();

			result
				.Select(x => x.Child.ChildID)
				.OrderBy(i => i)
				.ShouldBe(Child
					.Where(c => (c.ParentID == 1) == intersect)
					.Select(c => c.ChildID)
					.OrderBy(i => i));

			result
				.ShouldAllBe(x => x.Child.Parent != null && x.Child.Parent.ParentID == x.Child.ParentID);
		}

		// A Distinct() call lists its row when it is built, so a load over a member of the row would have to add to the list
		// afterwards. LoadWith over a member of that row is refused, as it is without a DISTINCT boundary, rather than
		// leaving the association unloaded: for an association, a collection and a ThenLoad.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctThenLoadWithOverMemberIsRefused([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var rows = db.Child
				.Select(c => new { Child = c, K = c.ChildID % 2 })
				.Distinct();

			Assert.That(
				() => rows
					.LoadWith(x => x.Child.Parent)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("is not an association"));

			Assert.That(
				() => rows
					.LoadWith(x => x.Child.GrandChildren)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("is not an association"));

			Assert.That(
				() => rows
					.LoadWith(x => x.Child.Parent)
					.ThenLoad(p => p!.Children)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("is not an association"));
		}

		// A value computed only from values the DISTINCT list holds as they are - the not-null test of a listed entity,
		// which the eager load of its association reads - is computed above the DISTINCT, not added to its list.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctEntityThenAssociationCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.LoadWith(c => c.Parent!.Children)
				.Select(c => new { Child = c, c.Parent })
				.Distinct();

			var result = query
				.ToList()
				.Select(r => $"{r.Child.ChildID}:{r.Parent!.Children.Count}")
				.OrderBy(s => s, StringComparer.Ordinal);

			// An explicit expected side: the loaded children are read through a navigation.
			var expected = Child
				.Select(c => $"{c.ChildID}:{Child.Count(o => o.ParentID == c.ParentID)}")
				.OrderBy(s => s, StringComparer.Ordinal);

			result.ShouldBe(expected);

			// Child.ParentID, Child.ChildID, Parent.ParentID, Parent.Value1
			DistinctColumnCounts(query)
				.ShouldAllBe(n => n == 4);
		}

		// A computed member that uses a parameter of a compiled query is its DISTINCT column too: the parameter is part
		// of the value, and the compiled query returns the rows the same query returns when it is not compiled.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void CompiledDistinctComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = CompiledQuery.Compile((IDataContext dc, int divisor) => dc
				.GetTable<Child>()
				.Select(c => new { K = (c.ChildID - c.ChildID % divisor) / divisor })
				.Distinct()
				.Select(x => new
				{
					x.K,
					Kids = dc
						.GetTable<Child>()
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.ToList(),
				}));

			// An explicit expected side: a compiled query is not an IQueryable that AssertQuery could run.
			foreach (var divisor in new[] { 10, 20 })
			{
				var expected = Format(
					Child
						.Select(c => (c.ChildID - c.ChildID % divisor) / divisor)
						.Distinct(),
					k => k,
					k => Child
						.Where(c => c.ParentID == k)
						.Select(c => c.ChildID));

				Format(query(db, divisor).ToList(), r => r.K, r => r.Kids)
					.ShouldBe(expected);
			}
		}

		// A correlated aggregate as the computed member: its lambda is part of the value. Several children count the same.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsRequiresCorrelatedSubquery]
		public void DistinctCorrelatedAggregateMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { N = db.Parent.Count(p => p.ParentID * 2 <= c.ParentID) })
				.Distinct()
				.Select(x => new
				{
					x.N,
					Kids = db.Child
						.Where(c => c.ParentID == x.N)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		// A DISTINCT over a computed member of another DISTINCT: each level reads the values of the level below from
		// its list.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void TwoDistinctLevelsThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10, M = c.ChildID % 2 })
				.Distinct()
				.Select(x => new { K2 = (x.K - x.K % 2) / 2 })
				.Distinct()
				.Select(x => new
				{
					x.K2,
					Kids = db.Child
						.Where(c => (c.ParentID - c.ParentID % 2) / 2 == x.K2)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedMemberThenOrderByThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Distinct()
				.OrderBy(x => x.K)
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		// The same with CteUnion and the bare ChildID / 10, which CteUnion orders its parent CTE by: the ordering is
		// rebuilt there from the operands of the computed member, and the operand joins the DISTINCT list. With the
		// remainder taken off, the rows are right. The providers that divide exactly are out (see the note on the
		// fixture), and so are those with no CTEs: they run the KeyedQuery fallback, which the test above covers.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ActiveIssue(6900, Details = "CteUnion: an ordering over a computed DISTINCT member is rebuilt from its operands in the parent CTE", ErrorMessage = "Expected and result lists are different. Length:")]
		public void DistinctComputedMemberThenOrderByThenCollectionCteUnion(
			[DataSources(
				TestProvName.AllAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllMySql, TestProvName.AllFirebirdLess3,
				TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllInformix, TestProvName.AllSapHana)]
			string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query = db.Child
				.Select(c => new { K = c.ChildID / 10 })
				.Distinct()
				.OrderBy(x => x.K)
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		// A DISTINCT row that is a single computed value: the row is the value, read from its one column.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedScalarThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => (c.ChildID - c.ChildID % 10) / 10)
				.Distinct()
				.Select(k => new
				{
					K = k,
					Kids = db.Child
						.Where(c => c.ParentID == k)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
			DistinctColumnCounts(query)
				.ShouldAllBe(n => n == 1);
		}

		// A DISTINCT row whose only member is a computed bool.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctComputedBoolThenCollection([DataSources] string context)
		{
			AssertDistinctComputedBoolThenCollection(context, EagerLoadingStrategy.Default);
		}

		// The same with the strategies that read the parent rows first and pass their keys to the child query.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ActiveIssue(6902, Configuration = TestProvName.AllFirebirdLess3, ErrorType = typeof(NullReferenceException), Details = "KeyedQuery and CteUnion: the parent query of a collection keyed by a bool fails to set its parameters")]
		public void DistinctComputedBoolThenKeyedCollection([DataSources] string context, [Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			AssertDistinctComputedBoolThenCollection(context, strategy);
		}

		void AssertDistinctComputedBoolThenCollection(string context, EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { Odd = c.ChildID % 2 == 1 })
				.Distinct()
				.Select(x => new
				{
					x.Odd,
					Kids = db.Child
						.Where(c => (c.ChildID % 2 == 1) == x.Odd)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		// Grouping DISTINCT rows by a nested computed member groups the DISTINCT rows, not the rows below them.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctNestedComputedMemberThenGroupBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Select(c => new { A = new { K = (c.ChildID - c.ChildID % 20) / 20 }, M = c.ChildID % 2 })
				.Distinct()
				.GroupBy(x => x.A.K)
				.Select(g => new { g.Key, Count = g.Count() });

			AssertQuery(query);
		}

		// A value computed inside a scalar subquery.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void DistinctComputedScalarSubqueryMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			IgnoreKeyedStrategyOnAccess(context, strategy);

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new
				{
					F = db.Parent
						.Where(p => p.ParentID == c.ParentID)
						.Select(p => p.ParentID % 2)
						.FirstOrDefault(),
				})
				.Distinct()
				.Select(x => new
				{
					x.F,
					Kids = db.Parent
						.Where(p => p.ParentID % 2 == x.F)
						.Select(p => p.ParentID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		// The value of a scalar subquery is computed even when the subquery selects a plain column: it is the DISTINCT
		// column, not a value rebuilt from the column the subquery is correlated by.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void DistinctScalarSubqueryMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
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

		// The join condition reads the DISTINCT column. Where the outer join is not an APPLY, the condition that moves
		// out of it into the ON computes the subquery again from the column it is correlated by, which joins the
		// DISTINCT list; master does the same. Access rejects the SQL that results.
		// Sybase has no APPLY for the scalar subquery; YDB rejects the null-safe comparison in an ON; SAP HANA rejects the
		// LATERAL of the scalar subquery inside the LATERAL of the join.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		[ActiveIssue(6901, Configurations = [TestProvName.AllSQLite, TestProvName.AllMySql57, TestProvName.AllMariaDB, ProviderName.PostgreSQL92, TestProvName.AllFirebirdLess4, TestProvName.AllDB2], Details = "A join condition moved out of an APPLY over a DISTINCT computes a scalar-subquery column of the DISTINCT again and lifts its correlation into the DISTINCT list", ErrorMessage = "Expected and result lists are different. Length:")]
		[ActiveIssue(6901, Configuration = TestProvName.AllNativeAccess, Details = "A join condition moved out of an APPLY over a DISTINCT computes a scalar-subquery column of the DISTINCT again and lifts its correlation into the DISTINCT list", ErrorMessage = "in query expression")]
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

		// The same join condition in an inner join.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		[ActiveIssue(6901, Configurations = [TestProvName.AllSQLite, TestProvName.AllMySql57, TestProvName.AllMariaDB, ProviderName.PostgreSQL92, TestProvName.AllFirebirdLess4, TestProvName.AllDB2], Details = "A join condition moved out of an APPLY over a DISTINCT computes a scalar-subquery column of the DISTINCT again and lifts its correlation into the DISTINCT list", ErrorMessage = "Expected and result lists are different. Length:")]
		[ActiveIssue(6901, Configuration = TestProvName.AllNativeAccess, Details = "A join condition moved out of an APPLY over a DISTINCT computes a scalar-subquery column of the DISTINCT again and lifts its correlation into the DISTINCT list", ErrorMessage = "in query expression")]
		public void InnerJoinedDistinctScalarSubqueryMember([DataSources] string context)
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
				select new { p.ParentID, x.F };

			AssertQuery(query);
		}

		// The same join condition over a correlated COUNT.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6901, Configurations = [TestProvName.AllSQLite, TestProvName.AllMySql57, TestProvName.AllMariaDB, ProviderName.PostgreSQL92, TestProvName.AllFirebirdLess4, TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllSybase], Details = "A join condition moved out of an APPLY over a DISTINCT computes a scalar-subquery column of the DISTINCT again and lifts its correlation into the DISTINCT list", ErrorMessage = "Expected and result lists are different. Length:")]
		[ActiveIssue(6901, Configuration = TestProvName.AllNativeAccess, Details = "A join condition moved out of an APPLY over a DISTINCT computes a scalar-subquery column of the DISTINCT again and lifts its correlation into the DISTINCT list", ErrorMessage = "in query expression")]
		public void OuterJoinedDistinctCorrelatedCountMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db.Child
					.Select(c => new
					{
						N = db.Child.Count(k => k.ParentID == c.ParentID),
					})
					.Distinct()
					.Where(x => x.N == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, N = (int?)x!.N };

			AssertQuery(query);
		}

#if NET5_0_OR_GREATER
		// The ON list of a DISTINCT ON defines its rows, not the select list: the values of its rows are read as from
		// any other subquery, and the association of the entity it keeps still loads.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void DistinctOnComputedKeyThenLoadWith([IncludeDataSources(true, TestProvName.AllPostgreSQL, ProviderName.DuckDB)] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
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
#endif

		// The other set-semantic operators already read the key from their own output; these keep them to it. On SQL CE,
		// where Except and Intersect are emulated with a SELECT DISTINCT, the DISTINCT rule above is what reads it.

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void UnionComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Union(db.Child.Select(c => new { K = c.ParentID }))
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		public void ExceptComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Except(db.Child
					.Where(c => c.ParentID == 1)
					.Select(c => new { K = c.ParentID }))
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		public void IntersectComputedMemberThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
				.Intersect(db.Child
					.Where(c => c.ParentID != 1)
					.Select(c => new { K = c.ParentID }))
				.Select(x => new
				{
					x.K,
					Kids = db.Child
						.Where(c => c.ParentID == x.K)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6541")]
		public void GroupByComputedKeyThenCollection([DataSources] string context, [ValueSource(nameof(Strategies))] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Child
				.GroupBy(c => (c.ChildID - c.ChildID % 10) / 10)
				.Select(g => new
				{
					K = g.Key,
					Kids = db.Child
						.Where(c => c.ParentID == g.Key)
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				});

			AssertQuery(query);
		}
	}
}
