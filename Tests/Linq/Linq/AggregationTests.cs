using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class AggregationTests : TestBase
	{
		#region Model

		[Table]
		sealed class Item
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column, NotNull]
			public string Name { get; set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ItemValue.ItemId))]
			public IQueryable<ItemValue> Values { get; set; } = null!;

			public static readonly Item[] Data =
			{
				new() { Id = 1, Name = "Item1" },
				new() { Id = 2, Name = "Item2" },
				new() { Id = 3, Name = "Item3" },
			};
		}

		[Table]
		sealed class ItemValue
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public int ItemId { get; set; }

			[Column, NotNull]
			public string ValueName { get; set; } = null!;

			[Column]
			public string? Value { get; set; }

			[Association(ThisKey = nameof(ItemId), OtherKey = nameof(Item.Id), CanBeNull = false)]
			public Item Item { get; set; } = null!;

			public static readonly ItemValue[] Data =
			{
				new() { Id = 1, ItemId = 1, ValueName = "Value1", Value = "10" },
				new() { Id = 2, ItemId = 1, ValueName = "Value2", Value = "20" },
				new() { Id = 3, ItemId = 2, ValueName = "Value3", Value = "30" },
				new() { Id = 4, ItemId = 2, ValueName = "Value4", Value = "abc" }, // non-parseable
				new() { Id = 5, ItemId = 2, ValueName = "Value5", Value = null },   // null value
				new() { Id = 6, ItemId = 3, ValueName = "Value6", Value = "100" },
			};
		}

		// Unmapped element type, as in the reported shape: a Count sent to SQL has no column to materialise it from.
		sealed class Payload;

		sealed class PayloadCollection : Collection<Payload>;

		[Table]
		sealed class CountTarget
		{
			[PrimaryKey] public int Id         { get; set; }
			[Column]     public int EmptyCount { get; set; }
			[Column]     public int ItemsCount { get; set; }
		}

		[Table]
		sealed class ParentRow
		{
			[Column, PrimaryKey] public int Id { get; set; }
		}

		[Table]
		sealed class Row
		{
			[Column, PrimaryKey] public int     Id       { get; set; }
			[Column]             public int     ParentId { get; set; }
			[Column]             public decimal Value    { get; set; }
		}

		#endregion

		[Test]
		public void SumByAssociationSubquery([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(Item.Data);
			using var values = db.CreateLocalTable(ItemValue.Data);

			var query = from i in items.LoadWith(x => x.Values)
				group i by i.Id
				into g
				select new
				{
					g.Key,
					Value1Sum = g.Sum(x => x.Values
						.Where(v => v.ValueName == "Value1")
						.Select(v => Sql.ConvertTo<int?>.From(v.Value))
						.SingleOrDefault() ?? 0)
				};

			AssertQuery(query);
		}

		// SqlCe: seeding the decimal rows overflows in BulkCopy (#4438).
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6210")]
		public async Task SumClampedValues(
			[DataSources(ProviderName.SqlCe)] string context,
			[Values] bool useSelector)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(new[]
			{
				new ParentRow { Id = 1 },
				new ParentRow { Id = 2 },
				new ParentRow { Id = 3 },
			});
			using var rows = db.CreateLocalTable(new[]
			{
				new Row { Id = 1, ParentId = 1, Value =    5.5m  },
				new Row { Id = 2, ParentId = 1, Value = -100m    },
				new Row { Id = 3, ParentId = 1, Value =    2.25m },
				new Row { Id = 4, ParentId = 1, Value =    0m    },
				new Row { Id = 5, ParentId = 2, Value =   -4m    },
			});

			var query = useSelector
				? parents.OrderBy(parent => parent.Id)
					.Select(parent => rows
						.Where(row => row.ParentId == parent.Id)
						.Sum(row => Math.Max(0m, row.Value)))
				: parents.OrderBy(parent => parent.Id)
					.Select(parent => rows
						.Where(row => row.ParentId == parent.Id)
						.Select(row => Math.Max(0m, row.Value))
						.Sum());

			var totals = await query.ToListAsync();

			// Mixed values, only negative values, and no rows must all use LINQ Sum semantics.
			// Rounded rather than compared within a delta, so the totals stay ordered by parent: AseClient on
			// .NET 11 reads 7.75 as 7.7500000000000001613292832525 (AseClient#240).
			totals.Select(t => Math.Round(t, 10)).ShouldBe([7.75m, 0m, 0m]);
		}

		// SqlCe: seeding the decimal rows overflows in BulkCopy (#4438).
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6210")]
		public async Task SumClampedValuesPreservesOuterOperators(
			[DataSources(ProviderName.SqlCe)] string context,
			[Values] bool applyFilter)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(new[]
			{
				new ParentRow { Id = 1 },
				new ParentRow { Id = 2 },
				new ParentRow { Id = 3 },
			});
			using var rows = db.CreateLocalTable(new[]
			{
				new Row { Id = 1, ParentId = 1, Value =    5.5m  },
				new Row { Id = 2, ParentId = 1, Value = -100m    },
				new Row { Id = 3, ParentId = 1, Value =    2.25m },
				new Row { Id = 4, ParentId = 1, Value =    0m    },
				new Row { Id = 5, ParentId = 2, Value =   -4m    },
			});

			var query = applyFilter
				? parents.OrderBy(parent => parent.Id)
					.Select(parent => rows
						.Where(row => row.ParentId == parent.Id)
						.Select(row => Math.Max(0m, row.Value))
						.Where(value => value > 3m)
						.Sum())
				: parents.OrderBy(parent => parent.Id)
					.Select(parent => rows
						.Where(row => row.ParentId == parent.Id)
						.Select(row => Math.Max(0m, row.Value))
						.Select(value => value + 1m)
						.Sum());

			var totals   = await query.ToListAsync();
			var expected = applyFilter ? new[] { 5.5m, 0m, 0m } : new[] { 11.75m, 1m, 0m };

			totals.Select(t => Math.Round(t, 10)).ShouldBe(expected);
		}

		class User
		{
			public int    Id   { get; set; }
			public string Name { get; set; } = null!;
		}

		class UserMachineAssignment
		{
			public int    UserId    { get; set; }
			public string MachineId { get; set; } = null!;

			[Association(ThisKey = nameof(MachineId), OtherKey = nameof(Machine.Id), CanBeNull = false)]
			public Machine Machine { get; set; } = null!;
		}

		class Machine
		{
			public string Id   { get; set; } = null!;
			public string Name { get; set; } = null!;
		}

		[Test]
		public void LeftJoinToStringAggregate([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL15Plus)] string context)
		{
			using var db     = GetDataContext(context);

			var users = new[]
			{
				new User { Id = 1, Name = "User1" },
				new User { Id = 2, Name = "User2" },
			};

			var userMachineAssignments = new[]
			{
				new UserMachineAssignment { UserId = 1, MachineId = "M1" },
				new UserMachineAssignment { UserId = 1, MachineId = "M2" },
				new UserMachineAssignment { UserId = 2, MachineId = "M3" },
			};

			var machines = new[]
			{
				new Machine { Id = "M1", Name = "Machine1" },
				new Machine { Id = "M2", Name = "Machine2" },
				new Machine { Id = "M3", Name = "Machine3" },
			};

			using var usersTable                  = db.CreateLocalTable(users);
			using var userMachineAssignmentsTable = db.CreateLocalTable(userMachineAssignments);
			using var machinesTable               = db.CreateLocalTable(machines);

			var aggregatedQuery = 
				from uma in userMachineAssignmentsTable.LoadWith(x => x.Machine)
				group uma by uma.UserId into g
				select new
				{
					UserId = g.Key, 
					MachineNames = g.StringAggregate(", ", m => m.Machine.Name)
						.OrderBy(x => x.Machine.Name)
						.ToValue(),
					Count = g.Count()
				};

			var query =
				from u in usersTable
				from aq in aggregatedQuery.Where(aq => aq.UserId == u.Id)
					.DefaultIfEmpty()
				select new
				{
					u.Id,
					u.Name,
					aq.MachineNames,
					aq.Count
				};

			AssertQuery(query);
		}

		[Test]
		public void ClosureListCountTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var someList = new List<int>();

			using var db    = GetDataConnection(context);
			using var items = db.CreateLocalTable(Item.Data);

			var rows = items.Where(i => i.Id == someList.Count).ToArray();

			db.LastQuery!.ShouldNotContain("COUNT(");
			rows.ShouldBeEmpty();
		}

		[Test]
		public void ClosureListSumTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var someList = new List<int>();

			using var db    = GetDataConnection(context);
			using var items = db.CreateLocalTable(Item.Data);

			var rows = items.Where(i => i.Id == someList.Sum()).ToArray();

			db.LastQuery!.ShouldNotContain("SUM(");
			rows.ShouldBeEmpty();
		}

		[Test]
		public void ClosureListMinTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var someList = new List<int> { 0 };

			using var db    = GetDataConnection(context);
			using var items = db.CreateLocalTable(Item.Data);

			var rows = items.Where(i => i.Id == someList.Min()).ToArray();

			db.LastQuery!.ShouldNotContain("MIN(");
			rows.ShouldBeEmpty();
		}

		[Test]
		public void ClosureListMaxTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var someList = new List<int> { 0 };

			using var db    = GetDataConnection(context);
			using var items = db.CreateLocalTable(Item.Data);

			var rows = items.Where(i => i.Id == someList.Max()).ToArray();

			db.LastQuery!.ShouldNotContain("MAX(");
			rows.ShouldBeEmpty();
		}

		[Test]
		public void ClosureListAverageTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var someList = new List<int> { 0 };

			using var db    = GetDataConnection(context);
			using var items = db.CreateLocalTable(Item.Data);

			var rows = items.Where(i => i.Id == (int)someList.Average()).ToArray();

			db.LastQuery!.ShouldNotContain("AVG(");
			rows.ShouldBeEmpty();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5557")]
		public void ClosureCollectionCountInInsertSetter([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<CountTarget>();

			var empty = new PayloadCollection();
			var items = new PayloadCollection { new Payload(), new Payload() };

			table.Insert(() => new CountTarget
			{
				Id         = 1,
				EmptyCount = empty.Count,
				ItemsCount = items.Count,
			});

			LastQuery!.ShouldNotContain("COUNT(", Case.Insensitive);

			var record = table.Single();

			record.EmptyCount.ShouldBe(0);
			record.ItemsCount.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5557")]
		public void ClosureCollectionCountInWhere([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new CountTarget { Id = 1, EmptyCount = 0, ItemsCount = 2 },
				new CountTarget { Id = 2, EmptyCount = 1, ItemsCount = 2 },
			});

			var empty = new PayloadCollection();
			var items = new PayloadCollection { new Payload(), new Payload() };

			var ids = table
				.Where(t => t.ItemsCount == items.Count && t.EmptyCount == empty.Count)
				.Select(t => t.Id)
				.ToArray();

			LastQuery!.ShouldNotContain("COUNT(", Case.Insensitive);

			ids.ShouldBe(new[] { 1 });
		}

		// MIN/MAX over a boolean is folded to 1/0 and the function retyped, because MAX(bit) / max(boolean) is
		// invalid on most providers. The argument may arrive as a bare predicate or already folded to a value
		// (a ternary): both have to end up as a single CASE, and the result must still read back as a bool.
		[Test]
		public void MinMaxOverBooleanExpression([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(Item.Data);

			var max        = items.Max(i => i.Id == 2);
			var min        = items.Min(i => i.Id == 2);
			var maxTernary = items.Max(i => i.Id == 2 ? true : false);
			var minTernary = items.Min(i => i.Id == 2 ? true : false);

			max.ShouldBe(Item.Data.Max(i => i.Id == 2));
			min.ShouldBe(Item.Data.Min(i => i.Id == 2));
			maxTernary.ShouldBe(max);
			minTernary.ShouldBe(min);

			// A condition whose branches are themselves boolean is NOT a folded predicate — it still needs the
			// 1/0 fold, or MAX(boolean) / MAX(bit) reaches the provider.
			var maxCondition = items.Max(i => i.Id == 2 ? i.Name != null : i.Id > 1);
			var minCondition = items.Min(i => i.Id == 2 ? i.Name != null : i.Id > 1);

			maxCondition.ShouldBe(Item.Data.Max(i => i.Id == 2 ? i.Name != null : i.Id > 1));
			minCondition.ShouldBe(Item.Data.Min(i => i.Id == 2 ? i.Name != null : i.Id > 1));
		}

		[Test]
		public void MinMaxOverBooleanExpressionGrouped([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var values = db.CreateLocalTable(ItemValue.Data);

			var actual = values
				.GroupBy(v => v.ItemId)
				.Select(g => new
				{
					ItemId = g.Key,
					Max    = g.Max(v => v.Value == "10"),
					Min    = g.Min(v => v.Value == "10"),
				})
				.OrderBy(r => r.ItemId)
				.ToList();

			var expected = ItemValue.Data
				.GroupBy(v => v.ItemId)
				.Select(g => new
				{
					ItemId = g.Key,
					Max    = g.Max(v => v.Value == "10"),
					Min    = g.Min(v => v.Value == "10"),
				})
				.OrderBy(r => r.ItemId)
				.ToList();

			actual.ShouldBe(expected);
		}

		/// <summary>
		/// An aggregate whose selector cannot be translated refuses the same way inside a projection as it does on
		/// its own, and refuses while the query is still being built.
		/// </summary>
		/// <remarks>
		/// The projection form used to leave the internal <c>AggregateExecute</c> marker in the materialization
		/// lambda: the query ran without its aggregate and then failed on the client with
		/// <c>There is no method 'AggregateExecute'</c>. https://github.com/linq2db/linq2db/issues/5787
		/// <para>
		/// <see cref="DateTime.ToBinary"/> is a selector no provider translates, so the refusal is
		/// provider-independent and SQLite alone covers it.
		/// </para>
		/// </remarks>
		[Test]
		public void UntranslatableAggregateInProjectionRefusesLikeTheBareForm([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var bare = Shouldly.Should.Throw<LinqToDBException>(() => db.Types.Min(t => t.DateTimeValue.ToBinary()));

			var projected = Shouldly.Should.Throw<LinqToDBException>(() => db.Types
				.Select(_ => new { Min = db.Types.Min(t => t.DateTimeValue.ToBinary()) })
				.First());

			projected.Message.ShouldBe(bare.Message);

			// Both refusals happen while building the query, so nothing was ever sent.
			db.LastQuery.ShouldBeNull();
		}

		/// <summary>
		/// <c>Max</c>, <c>Sum</c>, <c>Average</c> and a direct <c>AggregateExecute</c> call refuse inside a projection as
		/// <c>Min</c> does.
		/// </summary>
		/// <remarks>
		/// Provider-independent for the same reason as the test above: no provider translates
		/// <see cref="DateTime.ToBinary"/>.
		/// </remarks>
		[Test]
		public void UntranslatableAggregateInProjectionRefusesForEveryAggregate([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			Assert.That(() => db.Types
				.Select(_ => new { Value = db.Types.Max(t => t.DateTimeValue.ToBinary()) })
				.First(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Types
				.Select(_ => new { Value = db.Types.Sum(t => t.DateTimeValue.ToBinary()) })
				.First(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Types
				.Select(_ => new { Value = db.Types.Average(t => t.DateTimeValue.ToBinary()) })
				.First(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Types
				.Select(_ => new { Value = db.Types.AggregateExecute(e => e.Min(t => t.DateTimeValue.ToBinary())) })
				.First(), Throws.TypeOf<LinqToDBException>());
		}

		/// <summary>
		/// The other positions an aggregate can take. An uncorrelated <c>OrderBy</c> or <c>GroupBy</c> key used to be
		/// dropped as a per-query constant and the query ran; it now refuses like the bare form.
		/// </summary>
		/// <remarks>
		/// Provider-independent for the same reason as the tests above: no provider translates
		/// <see cref="DateTime.ToBinary"/>.
		/// </remarks>
		[Test]
		public void UntranslatableAggregateRefusesInPredicateOrderByAndGrouping([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			Assert.That(() => db.Types
				.Where(_ => db.Types.Min(t => t.DateTimeValue.ToBinary()) > 0)
				.ToArray(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Types
				.OrderBy(_ => db.Types.Min(t => t.DateTimeValue.ToBinary()))
				.ToArray(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Types
				.GroupBy(_ => db.Types.Max(t => t.DateTimeValue.ToBinary()))
				.Select(g => g.Count())
				.ToArray(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Types
				.GroupBy(t => t.ID)
				.Select(g => new { Min = g.Min(t => t.DateTimeValue.ToBinary()) })
				.ToArray(), Throws.TypeOf<LinqToDBException>());
		}

		/// <summary>
		/// The correlated forms refuse too: a filtered subquery and a navigation inside a projection, and a filtered
		/// subquery inside a predicate.
		/// </summary>
		/// <remarks>
		/// Inside a projection the correlated form used to run the query and only then fail, with
		/// <c>must be reducible node</c> for the subquery and <c>There is no method 'AggregateExecute'</c> for the
		/// navigation. Inside a predicate it refused already, but its message named the internal <c>AggregateExecute</c>
		/// call.
		/// <para>
		/// Provider-independent for the same reason as the tests above: no provider translates
		/// <see cref="DateTime.ToBinary"/> or <see cref="NoTranslation"/>.
		/// </para>
		/// </remarks>
		[Test]
		public void UntranslatableCorrelatedAggregateRefuses([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			Assert.That(() => db.Types
				.Select(x => new
				{
					x.ID,
					Min = db.Types
						.Where(t => t.ID == x.ID)
						.Min(t => t.DateTimeValue.ToBinary()),
				})
				.ToArray(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Parent
				.Select(p => new
				{
					p.ParentID,
					Max = p.Children.Max(c => NoTranslation(c.ChildID)),
				})
				.ToArray(), Throws.TypeOf<LinqToDBException>());

			var predicate = Shouldly.Should.Throw<LinqToDBException>(() => db.Types
				.Where(x => db.Types
					.Where(t => t.ID == x.ID)
					.Min(t => t.DateTimeValue.ToBinary()) > 0)
				.ToArray());

			predicate.Message.ShouldNotContain(nameof(LinqExtensions.AggregateExecute));

			// Every refusal happens while building the query, so nothing was ever sent.
			db.LastQuery.ShouldBeNull();
		}

		/// <summary>
		/// A method linq2db has no SQL translation for.
		/// </summary>
		static long NoTranslation(int value) => value;

#if NET8_0_OR_GREATER
		/// <summary>
		/// The aggregate's own body translates; its <b>source</b> is what refuses, and it refuses with a detail
		/// message rather than an error expression. That detail must survive into the projection form too.
		/// </summary>
		/// <remarks>
		/// Provider-independent: <c>DistinctBy</c> without an ordering key is refused by the query builder itself, before
		/// any provider is asked for SQL.
		/// </remarks>
		[Test]
		public void UnbuildableAggregateSourceKeepsItsDetailMessage([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var bare = Shouldly.Should.Throw<LinqToDBException>(() => db.Types
				.DistinctBy(t => t.SmallIntValue)
				.Min(t => t.ID));

			var projected = Shouldly.Should.Throw<LinqToDBException>(() => db.Types
				.Select(_ => new { Min = db.Types.DistinctBy(t => t.SmallIntValue).Min(t => t.ID) })
				.First());

			bare.Message.ShouldContain(ErrorHelper.Error_DistinctByRequiresOrderBy);
			projected.Message.ShouldBe(bare.Message);
		}
#endif

		/// <summary>
		/// The unchanged path: an aggregate the provider can translate still builds and runs inside the same
		/// projection shape the refusals above use.
		/// </summary>
		/// <remarks>
		/// SQLite only because it is the control for the SQLite-only refusals above: it runs the same projection shape on
		/// the same providers.
		/// </remarks>
		[Test]
		public void TranslatableAggregateInProjectionStillRuns([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataConnection(context);
			using var items = db.CreateLocalTable(Item.Data);

			var row = items
				.Select(_ => new
				{
					Min = items.Min(i => i.Id),
					Max = items.Max(i => i.Id),
					Sum = items.Sum(i => i.Id),
				})
				.First();

			row.Min.ShouldBe(Item.Data.Min(i => i.Id));
			row.Max.ShouldBe(Item.Data.Max(i => i.Id));
			row.Sum.ShouldBe(Item.Data.Sum(i => i.Id));
		}

		/// <summary>
		/// A value added to a sum keeps its own precision rather than the summand column's.
		/// </summary>
		/// <remarks>
		/// The descriptor of the summed column describes how the sum is read back, and for a duration that is what
		/// carries its unit - but it does not describe how wide the sum is, because a sum outgrows the column it is
		/// taken from. A literal typed from that descriptor is narrowed to the column's own scale, and one finer than
		/// the column holds rounds to zero, which makes the addition disappear with nothing raised to report it.
		/// <para>
		/// Asserted on ClickHouse because it writes the width into the literal itself - <c>toDecimal64(…, 4)</c>
		/// against <c>toDecimal128(…, 10)</c> - so the narrowing is visible in the result rather than only in a plan.
		/// </para>
		/// </remarks>
		[Test]
		public void ValueBesideASumKeepsItsOwnPrecision([IncludeDataSources(false, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var sums = db.Types
				.GroupBy(x => x.ID)
				.Select(g => g.Sum(x => x.MoneyValue))
				.ToArray();

			var shifted = db.Types
				.GroupBy(x => x.ID)
				.Select(g => g.Sum(x => x.MoneyValue))
				.Select(s => s + 0.00005m)
				.ToArray();

			// The addend is smaller than the column's declared scale, so an empty set would satisfy the comparison
			// below without exercising anything.
			sums.ShouldNotBeEmpty();

			// Order-insensitive because nothing here is about order: the two queries are executed separately and
			// grouped without one, and ClickHouse aggregates in parallel, so a positional match would hold by
			// accident. What is asserted is that the addend keeps its own scale, which is per-value.
			shifted.ShouldBe(sums.Select(s => s + 0.00005m), ignoreOrder: true);
		}

		sealed class DecimalIdentityConverter() : ValueConverter<decimal, decimal>(v => v, v => v, false);

		sealed class ScaledDecimalRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 2)]
			public decimal Value { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2), ValueConverter(ConverterType = typeof(DecimalIdentityConverter))]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 2)]
			public decimal Converted { get; set; }
		}

		/// <summary>
		/// A literal finer than an aggregated column's scale keeps its digits when compared with the aggregate, and so does
		/// a captured list beside an aggregate over a column with a value converter: MAX is a computed value with no stored
		/// scale to match.
		/// </summary>
		/// <remarks>
		/// A literal compared with an aggregate over the converted column is not asserted: it is written in the column's
		/// terms, and ClickHouse narrows it while YDB refuses it, on master too.
		/// <para>
		/// SqlCe is left out because it compares a decimal literal at the other side's scale (#6062).
		/// </para>
		/// </remarks>
		[Test]
		public void LiteralComparedWithAggregateKeepsItsOwnScale([DataSources(TestProvName.AllSqlCe)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new ScaledDecimalRow { Id = 1, Value = 1.00m, Converted = 1.00m } });

			var finer = new[] { 1.004m };

			var equal = t
				.GroupBy(r => r.Id)
				.Count(g => g.Max(r => r.Value) == 1.004m);

			equal.ShouldBe(0);

			var below = t
				.GroupBy(r => r.Id)
				.Count(g => g.Max(r => r.Value) < 1.004m);

			below.ShouldBe(1);

			var convertedCaptured = t
				.GroupBy(r => r.Id)
				.Count(g => finer.Contains(g.Max(r => r.Converted)));

			convertedCaptured.ShouldBe(0);
		}

		sealed class ComputedDecimalRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 12)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 12)]
			public decimal Fine { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 2)]
			public decimal Wide { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 0)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 0)]
			public decimal Whole { get; set; }

			public static readonly ComputedDecimalRow[] Data =
			[
				new() { Id = 1, Fine = 1.000000000005m, Wide = 12345678901234.50m, Whole = 5m },
			];
		}

		/// <summary>
		/// A literal compared with a computed decimal - a function, a conditional, an aggregate - keeps its digits when
		/// the computed value's own type holds them, whether that type is finer or wider than the provider's default
		/// decimal.
		/// </summary>
		/// <remarks>
		/// <c>Fine</c> has more fraction digits than ClickHouse's and YDB's default decimal, <c>Wide</c> more integer
		/// digits than YDB's. The last arm is an edge of the widening: a literal's trailing zeros must not widen it.
		/// </remarks>
		[Test]
		public void ComputedDecimalComparedWithLiteralKeepsItsDigits([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(ComputedDecimalRow.Data);

			var fineAbs = t.Count(r => Math.Abs(r.Fine) == 1.000000000005m);

			fineAbs.ShouldBe(1);

			var fineConditional = t.Count(r => (r.Id > 0 ? r.Fine : -r.Fine) == 1.000000000005m);

			fineConditional.ShouldBe(1);

			var fineMax = t
				.GroupBy(r => r.Id)
				.Count(g => g.Max(r => r.Fine) == 1.000000000005m);

			fineMax.ShouldBe(1);

			var wideAbs = t.Count(r => Math.Abs(r.Wide) == 12345678901234.50m);

			wideAbs.ShouldBe(1);

			var wideConditional = t.Count(r => (r.Id > 0 ? r.Wide : -r.Wide) == 12345678901234.50m);

			wideConditional.ShouldBe(1);

			var wideMax = t
				.GroupBy(r => r.Id)
				.Count(g => g.Max(r => r.Wide) == 12345678901234.50m);

			wideMax.ShouldBe(1);

			var wholeTrailingZeros = t.Count(r => Math.Abs(r.Whole) == 5.00m);

			wholeTrailingZeros.ShouldBe(1);
		}

		/// <summary>
		/// A literal finer than a computed decimal that is nearly full compares without overflowing.
		/// </summary>
		/// <remarks>
		/// On ClickHouse the literal must not stay in the operand's <c>Decimal64</c> family once its scale is raised.
		/// Firebird is left out: it overflows aligning a nearly full <c>DECIMAL(18,2)</c> to a finer scale, on master too
		/// ("numeric value is out of range", measured on Firebird 3 and 5).
		/// </remarks>
		[Test]
		public void FinerLiteralBesideNearFullDecimalDoesNotOverflow([DataSources(TestProvName.AllFirebird)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(ComputedDecimalRow.Data);

			var wideMaxFinerLiteral = t
				.GroupBy(r => r.Id)
				.Count(g => g.Max(r => r.Wide) == 1.000001m);

			wideMaxFinerLiteral.ShouldBe(0);
		}

		sealed class ClickHouseDecimal32Row
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Decimal32, Precision = 9, Scale = 2)]
			public decimal Value { get; set; }
		}

		/// <summary>
		/// A literal finer than a nearly full computed ClickHouse <c>Decimal32</c> compares without overflowing, as one
		/// beside a <c>Decimal64</c> does.
		/// </summary>
		[Test]
		public void FinerLiteralBesideNearFullClickHouseDecimal32([IncludeDataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new ClickHouseDecimal32Row { Id = 1, Value = 9999999.99m } });

			var maxFinerLiteral = t
				.GroupBy(r => r.Id)
				.Count(g => g.Max(r => r.Value) == 1.004m);

			maxFinerLiteral.ShouldBe(0);
		}

		sealed class YdbWideDecimalRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 35, Scale = 2)]
			public decimal Value { get; set; }
		}

		/// <summary>
		/// A literal finer than a computed decimal at YDB's precision limit is compared rather than refused.
		/// </summary>
		/// <remarks>
		/// YDB only: YQL refuses a decimal type above 35 digits, so widening a <c>Decimal(35,2)</c> operand for the
		/// literal's third fraction digit must stop at the limit.
		/// </remarks>
		[Test]
		public void ComputedDecimalAtTheYdbPrecisionLimit([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new YdbWideDecimalRow { Id = 1, Value = 1.00m              },
				new YdbWideDecimalRow { Id = 2, Value = 12345678901234.50m },
			});

			var finer = t.Count(r => Math.Abs(r.Value) == 1.004m);

			finer.ShouldBe(0);

			// The literal is typed narrower than the column here; the wide row must still compare as itself.
			var notFiner = t.Count(r => Math.Abs(r.Value) != 1.004m);

			notFiner.ShouldBe(2);

			var finerCaptured = new[] { 1.004m };

			var finerInList = t.Count(r => finerCaptured.Contains(Math.Abs(r.Value)));

			finerInList.ShouldBe(0);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/82")]
		public void GroupJoinCountAndSum([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			var resultQuery =
					from o in db.Parent
					join od in db.Child on o.ParentID equals od.ParentID into irc
					select new
					{
						ParentID    = o.ParentID,
						CountResult = irc.Count(),
						SumResult   = irc.Sum(x => x.ParentID)
					};

			var expectedQuery =
					from o in Parent
					join od in Child on o.ParentID equals od.ParentID into irc
					select new
					{
						ParentID    = o.ParentID,
						CountResult = irc.Count(),
						SumResult   = irc.Sum(x => x.ParentID)
					};

			AreEqual(expectedQuery, resultQuery);

			Assert.That(expectedQuery.Count(), Is.EqualTo(resultQuery.Count()));

			AreEqual(
				expectedQuery.Where(x => x.CountResult > 0),
				resultQuery.Where(x => x.CountResult > 0));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/82")]
		[ThrowsRequiresCorrelatedSubquery]
		public void AssociationCountAndSum([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var resultQuery =
							from o in db.Parent
							select new
							{
								ParentID    = o.ParentID,
								CountResult = o.Children.Count(),
								SumResult   = o.Children.Sum(x => x.ParentID)
							};

			var expectedQuery =
							from o in Parent
							select new
							{
								ParentID    = o.ParentID,
								CountResult = o.Children.Count(),
								SumResult   = o.Children.Sum(x => x.ParentID)
							};

			AreEqual(expectedQuery, resultQuery);

			Assert.That(expectedQuery.Count(), Is.EqualTo(resultQuery.Count()));

			AreEqual(expectedQuery.Where(x => x.CountResult > 0),
					 resultQuery.Where(x => x.CountResult > 0));
		}

		public class EmployeeTimeOffBalance
		{
			public virtual int              Id               { get; set; }
			public virtual TrackingTimeType TrackingTimeType { get; set; }
			public virtual TimeOffEmployee         Employee         { get; set; } = null!;
			public virtual int              EmployeeId       { get; set; }
		}

		public class TimeOffEmployee
		{
			public virtual int Id { get; set; }

			public virtual ICollection<TimeOffLeaveRequest> LeaveRequests { get; set; } = null!;
		}

		public class TimeOffLeaveRequest
		{
			public virtual int                                Id                      { get; set; }
			public virtual int                                EmployeeId              { get; set; }
			public virtual ICollection<TimeOffLeaveRequestDateEntry> LeaveRequestDateEntries { get; set; } = null!;
		}

		public class TimeOffLeaveRequestDateEntry
		{
			public virtual int      Id             { get; set; }
			public virtual decimal? EndHour        { get; set; }
			public virtual decimal? StartHour      { get; set; }
			public virtual int      LeaveRequestId { get; set; }
		}

		public enum TrackingTimeType
		{
			Hour,
			Day
		}

		[Sql.Extension("Sum({expr})", IsAggregate = true, ServerSideOnly = true)]
		private static TV SumCustom<T, TV>(IEnumerable<T> items, [ExprParameter] Expression<Func<T, TV>> expr)
		{
			throw new ServerSideOnlyException(nameof(SumCustom));
		}

		[Sql.Extension("Sum({items})", IsAggregate = true, ServerSideOnly = true)]
		private static T SumCustom<T>([ExprParameter] IEnumerable<T> items)
		{
			throw new ServerSideOnlyException(nameof(SumCustom));
		}

		[Sql.Extension("Sum({expr})", IsAggregate = true, ServerSideOnly = true)]
		private static TV SumCustomQuery<T, TV>(IQueryable<T> source, [ExprParameter] Expression<Func<T, TV>> expr)
		{
			return source.Provider.Execute<TV>(
				Expression.Call(
					null,
					MethodHelper.GetMethodInfo(SumCustomQuery, source, expr),
					source.Expression, Expression.Quote(expr)));
		}

		// The argument counts rows of the table the aggregate reads. A table in a variable is the same node in both places. SQLite
		// only: the query is built the same way for every provider.
		[Test]
		public void CustomAggregateOverSubQueryOfTheSameTable([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var children = db.GetTable<Child>();
			var expected = Child.Sum(c => Child.Count(x => x.ParentID == c.ParentID));

			var inSubQuery = db.Parent
				.Select(p => new { p.ParentID, Sum = SumCustom(children, c => children.Count(x => x.ParentID == c.ParentID)) })
				.ToList();

			var ofQuery = SumCustomQuery(children, c => children.Count(x => x.ParentID == c.ParentID));

			inSubQuery.Count.ShouldBe(Parent.Count());
			inSubQuery.ShouldAllBe(r => r.Sum == expected);
			ofQuery.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3259")]
		public void SubqueryAggregation([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllSqlServer2008Plus)] string context)
		{
			var ms      = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);

			builder.Entity<EmployeeTimeOffBalance>()
				.HasPrimaryKey(x => x.Id)
				.Association(x => x.Employee, x => x.EmployeeId, x => x.Id, canBeNull: false);

			builder.Entity<TimeOffEmployee>()
				.Property(e => e.Id).HasColumnName("EmployeeId").IsPrimaryKey()
				.Association(x => x.LeaveRequests, x => x.Id, x => x.EmployeeId, canBeNull: false);

			builder.Entity<TimeOffLeaveRequest>()
				.HasPrimaryKey(x => x.Id)
				.Association(x => x.LeaveRequestDateEntries, x => x.Id, x => x.LeaveRequestId, canBeNull: false);

			builder.Entity<TimeOffLeaveRequestDateEntry>()
				.HasPrimaryKey(x => x.Id);

			builder.Build();

			var timeOffBalances = new EmployeeTimeOffBalance[]{new()
				{
					Id               = 1,
					EmployeeId       = 1,
					TrackingTimeType = TrackingTimeType.Hour
				},
				new ()
				{
					Id               = 2,
					EmployeeId       = 2,
					TrackingTimeType = TrackingTimeType.Day
				}};

			var employees = new TimeOffEmployee[] { new() { Id = 1 }, new() { Id = 2 } };

			var leaveRequests = new TimeOffLeaveRequest[]
			{
				new() { EmployeeId = 1, Id = 1 }, new() { EmployeeId = 1, Id = 2 },
				new() { EmployeeId = 2, Id = 3 }, new() { EmployeeId = 2, Id = 4 }
			};

			var dateEntry = new TimeOffLeaveRequestDateEntry[]
			{
				new() { Id = 1, StartHour = 1, EndHour = 12, LeaveRequestId = 1 },
				new() { Id = 2, StartHour = 2, EndHour = 13, LeaveRequestId = 1 },
				new() { Id = 3, StartHour = 3, EndHour = 14, LeaveRequestId = 2 },
				new() { Id = 4, StartHour = 4, EndHour = 15, LeaveRequestId = 2 },
			};

			using var db = GetDataContext(context, ms);
			using (var employeeTimeOffBalances = db.CreateLocalTable(timeOffBalances))
			using (db.CreateLocalTable(employees))
			using (db.CreateLocalTable(leaveRequests))
			using (db.CreateLocalTable(dateEntry))
			{
				var query = employeeTimeOffBalances
						.Select(tracking => new
						{
							WithParentReference = (decimal?)tracking.Employee.LeaveRequests
								.SelectMany(e => e.LeaveRequestDateEntries)
								.Select(e =>
									tracking.TrackingTimeType == TrackingTimeType.Hour ? e.StartHour : e.EndHour)
								.DefaultIfEmpty(0)
								.Sum(),
							WithParentReferenceCustom1 = SumCustom(tracking.Employee.LeaveRequests
								.SelectMany(e => e.LeaveRequestDateEntries)
								.Select(e =>
									tracking.TrackingTimeType == TrackingTimeType.Hour ? e.StartHour : e.EndHour)
								.DefaultIfEmpty(0), x => x),
							WithParentReferenceCustom2 = SumCustom(tracking.Employee.LeaveRequests
								.SelectMany(e => e.LeaveRequestDateEntries)
								.Select(e =>
									tracking.TrackingTimeType == TrackingTimeType.Hour ? e.StartHour : e.EndHour)
								.DefaultIfEmpty(0)),
							WithoutParentReference = (decimal?)tracking.Employee.LeaveRequests
								.SelectMany(e => e.LeaveRequestDateEntries)
								.Select(e => e.StartHour != null ? e.StartHour : e.EndHour)
								.DefaultIfEmpty(0)
								.Sum()
						});

				var result = query.OrderBy(x => x.WithParentReference ?? 0)
						.ThenBy(x => x.WithParentReferenceCustom1         ?? 0)
						.ThenBy(x => x.WithParentReferenceCustom2         ?? 0)
						.ThenByDescending(x => x.WithoutParentReference   ?? 0)
						.ToArray();

				var expectedQuery = timeOffBalances
						.Select(tracking => new
						{
							WithParentReference = leaveRequests.Where(lr => lr.EmployeeId == tracking.EmployeeId)
								.SelectMany(e => dateEntry.Where(d => d.LeaveRequestId == e.Id))
								.Select(e =>
									tracking.TrackingTimeType == TrackingTimeType.Hour ? e.StartHour : e.EndHour)
								.DefaultIfEmpty(0)
								.Sum(),

							WithoutParentReference = leaveRequests.Where(lr => lr.EmployeeId == tracking.EmployeeId)
								.SelectMany(e => dateEntry.Where(d => d.LeaveRequestId == e.Id))
								.Select(e => e.StartHour != null ? e.StartHour : e.EndHour)
								.DefaultIfEmpty(0)
								.Sum()
						});

				var expected = expectedQuery
						.OrderBy(x => x.WithParentReference             ?? 0)
						.ThenByDescending(x => x.WithoutParentReference ?? 0)
						.ToArray();

				result.Length.ShouldBe(expected.Length);

				for (int i = 0; i < result.Length; i++)
				{
					result[i].WithParentReference.ShouldBe(expected[i].WithParentReference);
					result[i].WithoutParentReference.ShouldBe(expected[i].WithoutParentReference);
				}

			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/75")]
		[ThrowsRequiresCorrelatedSubquery]
		public void CorrelatedAggregatesInProjectionJoinedLater([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.Child.Select(c => new
			{
				c.ChildID,
				c.ParentID,
				CountChildren  = db.Child.Count(c2 => c2.ParentID == c.ParentID),
				CountChildren2 = db.Child.Count(c2 => c2.ParentID == c.ParentID),
				HasChildren    = db.Child.Any  (c2 => c2.ParentID == c.ParentID),
				HasChildren2   = db.Child.Any  (c2 => c2.ParentID == c.ParentID),
				AllChildren    = db.Child.All  (c2 => c2.ParentID == c.ParentID),
				AllChildrenMin = db.Child.Where(c2 => c2.ParentID == c.ParentID).Min(c2 => c2.ChildID),
				AllChildrenMax = db.Child.Where(c2 => c2.ParentID == c.ParentID).Max(c2 => c2.ChildID)
			});

			result =
				from child in result
				join parent in db.Parent on child.ParentID equals parent.ParentID
				where parent.Value1 < 7
				select child;

			var expected = Child.Select(c => new
			{
				c.ChildID,
				c.ParentID,
				CountChildren  = Child.Count(c2 => c2.ParentID == c.ParentID),
				CountChildren2 = Child.Count(c2 => c2.ParentID == c.ParentID),
				HasChildren    = Child.Any  (c2 => c2.ParentID == c.ParentID),
				HasChildren2   = Child.Any  (c2 => c2.ParentID == c.ParentID),
				AllChildren    = Child.All  (c2 => c2.ParentID == c.ParentID),
				AllChildrenMin = Child.Where(c2 => c2.ParentID == c.ParentID).Min(c2 => c2.ChildID),
				AllChildrenMax = Child.Where(c2 => c2.ParentID == c.ParentID).Max(c2 => c2.ChildID)
			});

			expected =
				from child in expected
				join parent in Parent on child.ParentID equals parent.ParentID
				where parent.Value1 < 7
				select child;

			AreEqual(expected, result);
		}
	}
}
