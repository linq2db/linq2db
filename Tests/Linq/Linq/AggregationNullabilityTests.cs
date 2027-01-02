using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class AggregationNullabilityTests : TestBase
	{
		#region Model

		[Table]
		sealed class Outer
		{
			[PrimaryKey] public int     Id      { get; set; }
			[Column]     public int     Group   { get; set; }

			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			[Column]     public decimal Anchor  { get; set; }

			public static readonly Outer[] Data =
			{
				// Group 1 has matching rows in Inner; Group 99 has none (empty subquery).
				new() { Id = 1, Group = 1,  Anchor = 100m },
				new() { Id = 2, Group = 99, Anchor = 200m },
			};
		}

		[Table]
		sealed class Inner
		{
			[PrimaryKey] public int     Id          { get; set; }
			[Column]     public int     Group       { get; set; }

			[Column] public int      IntValue       { get; set; }
			[Column] public int?     IntValueN      { get; set; }

			[Column(Configuration = ProviderName.Access, DataType = DataType.Int32)]
			[Column] public long     LongValue      { get; set; }

			[Column(Configuration = ProviderName.Access, DataType = DataType.Int32)]
			[Column] public long?    LongValueN     { get; set; }

			[Column] public float    FloatValue     { get; set; }
			[Column] public float?   FloatValueN    { get; set; }
			[Column] public double   DoubleValue    { get; set; }
			[Column] public double?  DoubleValueN   { get; set; }

			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			[Column] public decimal  DecimalValue   { get; set; }

			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			[Column] public decimal? DecimalValueN  { get; set; }

			public static readonly Inner[] Data =
			{
				new() { Id = 1, Group = 1,
					IntValue = 3, IntValueN = 3,
					LongValue = 3L, LongValueN = 3L,
					FloatValue = 3f, FloatValueN = 3f,
					DoubleValue = 3d, DoubleValueN = 3d,
					DecimalValue = 3m, DecimalValueN = 3m,
				},
				new() { Id = 2, Group = 1,
					IntValue = 7, IntValueN = 7,
					LongValue = 7L, LongValueN = 7L,
					FloatValue = 7f, FloatValueN = 7f,
					DoubleValue = 7d, DoubleValueN = 7d,
					DecimalValue = 7m, DecimalValueN = 7m,
				},
			};
		}

		#endregion

		#region Subquery arithmetic with aggregate (#5404 shape)

		// Reproduces the shape from #5404: outer arithmetic minus a subquery aggregate.
		// Empty inner must yield outer anchor unchanged (Sum semantics: empty -> 0).
		[Test]
		public void DecimalSumSubqueryArithmeticEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2 // Group=99, no matching inner rows
				select o.Anchor - inner.Where(i => i.Group == o.Group).Sum(i => i.DecimalValue);

			query.First().ShouldBe(200m);
		}

		[Test]
		public void DecimalSumSubqueryArithmeticNonEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 1 // Group=1, has 3+7=10 in inner
				select o.Anchor - inner.Where(i => i.Group == o.Group).Sum(i => i.DecimalValue);

			query.First().ShouldBe(90m);
		}

		#endregion

		#region Sum overloads — non-nullable in subquery (must wrap with COALESCE)

		[Test]
		public void SumIntSubqueryEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select 1000 - inner.Where(i => i.Group == o.Group).Sum(i => i.IntValue);

			query.First().ShouldBe(1000);
		}

		[Test]
		public void SumLongSubqueryEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select 1000L - inner.Where(i => i.Group == o.Group).Sum(i => i.LongValue);

			query.First().ShouldBe(1000L);
		}

		[Test]
		public void SumFloatSubqueryEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select 1000f - inner.Where(i => i.Group == o.Group).Sum(i => i.FloatValue);

			query.First().ShouldBe(1000f);
		}

		[Test]
		public void SumDoubleSubqueryEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select 1000d - inner.Where(i => i.Group == o.Group).Sum(i => i.DoubleValue);

			query.First().ShouldBe(1000d);
		}

		[Test]
		public void SumDecimalSubqueryEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select 1000m - inner.Where(i => i.Group == o.Group).Sum(i => i.DecimalValue);

			query.First().ShouldBe(1000m);
		}

		#endregion

		#region Sum overloads — nullable in subquery (must NOT wrap with COALESCE)

		[Test]
		public void SumNullableIntSubqueryEmpty_NoCoalesce([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select inner.Where(i => i.Group == o.Group).Sum(i => i.IntValueN);

			// nullable return — translator should not wrap with COALESCE
			query.ToSqlQuery().Sql.ToUpperInvariant().ShouldNotContain("COALESCE");
			query.First().ShouldBeNull();
		}

		[Test]
		public void SumNullableDecimalSubqueryEmpty_NoCoalesce([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select inner.Where(i => i.Group == o.Group).Sum(i => i.DecimalValueN);

			query.ToSqlQuery().Sql.ToUpperInvariant().ShouldNotContain("COALESCE");
			query.First().ShouldBeNull();
		}

		#endregion

		#region Min / Max / Avg in subquery — non-nullable keeps validator (LINQ throws on empty)

		// COALESCE is intentionally NOT applied to Min/Max/Avg: LINQ defines empty -> throw
		// InvalidOperationException for those, and silently substituting a default would
		// contradict both LINQ semantics and the existing Tests.Exceptions.AggregationTests.
		[Test]
		public void MinIntSubqueryNonEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 1
				select inner.Where(i => i.Group == o.Group).Min(i => i.IntValue);

			query.ToSqlQuery().Sql.ToUpperInvariant().ShouldNotContain("COALESCE");
			query.First().ShouldBe(3);
		}

		[Test]
		public void MaxIntSubqueryNonEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 1
				select inner.Where(i => i.Group == o.Group).Max(i => i.IntValue);

			query.ToSqlQuery().Sql.ToUpperInvariant().ShouldNotContain("COALESCE");
			query.First().ShouldBe(7);
		}

		[Test]
		public void AverageIntSubqueryNonEmpty([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 1
				select inner.Where(i => i.Group == o.Group).Average(i => i.IntValue);

			query.ToSqlQuery().Sql.ToUpperInvariant().ShouldNotContain("COALESCE");
			query.First().ShouldBe(5d); // (3+7)/2 = 5
		}

		// Empty Max in projection-as-aggregate must throw via the runtime validator
		// (matches Enumerable.Max contract and Tests.Exceptions.AggregationTests.NonNullableMax2).
		[Test]
		public void MaxIntSubqueryEmpty_Throws([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var outer = db.CreateLocalTable(Outer.Data);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query =
				from o in outer
				where o.Id == 2
				select inner.Where(i => i.Group == o.Group).Max(i => i.IntValue);

			Action act = () => query.First();
			act.ShouldThrow<InvalidOperationException>();
		}

		#endregion

		#region Top-level non-nullable Sum — unchanged (must NOT wrap)

		[Test]
		public void SumDecimalTopLevel_NoCoalesce([DataSources(false)] string context)
		{
			using var db    = GetDataConnection(context);
			using var inner = db.CreateLocalTable(Inner.Data);

			var query = inner.Where(i => i.Group == 1).Select(i => i.DecimalValue);
			// non-empty top-level: returns 10
			query.Sum().ShouldBe(10m);

			// per plan: top-level Sum keeps current behavior; no COALESCE wrapping at SQL level
			db.LastQuery!.ToUpperInvariant().ShouldNotContain("COALESCE");
		}

		#endregion

		[Table]
		sealed class NullableBoolTable
		{
			[PrimaryKey] public int   Id    { get; set; }
			[Column]     public int   Group { get; set; }
			[Column]     public bool? Value { get; set; }
			[Column]     public bool  Flag  { get; set; }
			[Column]     public int?  N     { get; set; }

			public static readonly NullableBoolTable[] Data =
			{
				// Group 1: only NULL; group 2: NULL and false; group 3: NULL and true; group 4: false and true.
				new() { Id = 1, Group = 1, Value = null,  Flag = false, N = null },
				new() { Id = 2, Group = 2, Value = null,  Flag = true,  N = null },
				new() { Id = 3, Group = 2, Value = false, Flag = false, N = 1    },
				new() { Id = 4, Group = 3, Value = null,  Flag = true,  N = null },
				new() { Id = 5, Group = 3, Value = true,  Flag = false, N = 5    },
				new() { Id = 6, Group = 4, Value = false, Flag = true,  N = 3    },
				new() { Id = 7, Group = 4, Value = true,  Flag = false, N = 2    },
			};
		}

		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		public void MinMaxNullableBoolGroupBy([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			var query =
				from t in table
				group t by t.Group into g
				orderby g.Key
				select new { g.Key, Min = g.Min(x => x.Value), Max = g.Max(x => x.Value), MinNot = g.Min(x => !x.Value), MaxNot = g.Max(x => !x.Value) };

			var expected =
				from t in NullableBoolTable.Data
				group t by t.Group into g
				orderby g.Key
				select new { g.Key, Min = g.Min(x => x.Value), Max = g.Max(x => x.Value), MinNot = g.Min(x => !x.Value), MaxNot = g.Max(x => !x.Value) };

			AreEqual(expected, query);
		}

		// A predicate cast to bool? is never NULL in C#: its SQL UNKNOWN is false, as for a predicate in any other value
		// slot. A lifted predicate over bool? is NULL where its operand is.
		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		[ActiveIssue(6773, Configuration = TestProvName.AllClickHouse, ErrorMessage = "{ Key = 1, EqTrue = False, NeFalse = True, Greater = False, NotEqual = True, NotFlag = True } <> { Key = 1, EqTrue = , NeFalse = True, Greater = , NotEqual = True, NotFlag = True }", Details = "no-declaration: ClickHouse aggregates the condition without the fold; UNKNOWN gives NULL instead of false")]
		public void MinMaxLiftedPredicates([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			var query =
				from t in table
				group t by t.Group into g
				orderby g.Key
				select new
				{
					g.Key,
					EqTrue   = g.Max(x => (bool?)(x.Value == true)),
					NeFalse  = g.Min(x => (bool?)(x.Value != false)),
					Greater  = g.Max(x => (bool?)(x.N > 2)),
					NotEqual = g.Min(x => (bool?)(x.N != 1)),
					NotFlag  = g.Max(x => !(bool?)x.Flag),
				};

			var expected =
				from t in NullableBoolTable.Data
				group t by t.Group into g
				orderby g.Key
				select new
				{
					g.Key,
					EqTrue   = g.Max(x => (bool?)(x.Value == true)),
					NeFalse  = g.Min(x => (bool?)(x.Value != false)),
					Greater  = g.Max(x => (bool?)(x.N > 2)),
					NotEqual = g.Min(x => (bool?)(x.N != 1)),
					NotFlag  = g.Max(x => !(bool?)x.Flag),
				};

			AreEqual(expected, query);
		}

		// The operand reaches the aggregate through an earlier projection: its C# type still decides.
		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		[ActiveIssue(6773, Configuration = TestProvName.AllClickHouse, ErrorMessage = "{ Key = 1, SelectEqTrue = False, SelectNot = , CastEqTrue = False, Conditional = , Coalesce = False, NestedNot =  } <> { Key = 1, SelectEqTrue = , SelectNot = , CastEqTrue = False, Conditional = , Coalesce = False, NestedNot =  }", Details = "no-declaration: ClickHouse aggregates the condition without the fold; UNKNOWN gives NULL instead of false")]
		public void MinMaxProjectedPredicates([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			var query =
				from t in table
				group t by t.Group into g
				orderby g.Key
				select new
				{
					g.Key,
					SelectEqTrue  = g
						.Select(x => (bool?)(x.Value == true))
						.Max(),
					SelectNot     = g
						.Select(x => !x.Value)
						.Min(),
					CastEqTrue    = g.Max(x => (bool?)x.Value == true),
					Conditional   = g.Max(x => x.Flag ? (bool?)(x.Value == true) : null),
					Coalesce      = g.Min(x => x.Value ?? x.Flag),
					NestedNot     = g.Min(x => x.Value == null ? (bool?)null : x.Flag ? !x.Value : x.Value),
				};

			var expected =
				from t in NullableBoolTable.Data
				group t by t.Group into g
				orderby g.Key
				select new
				{
					g.Key,
					SelectEqTrue  = g
						.Select(x => (bool?)(x.Value == true))
						.Max(),
					SelectNot     = g
						.Select(x => !x.Value)
						.Min(),
					CastEqTrue    = g.Max(x => (bool?)x.Value == true),
					Conditional   = g.Max(x => x.Flag ? (bool?)(x.Value == true) : null),
					Coalesce      = g.Min(x => x.Value ?? x.Flag),
					NestedNot     = g.Min(x => x.Value == null ? (bool?)null : x.Flag ? !x.Value : x.Value),
				};

			AreEqual(expected, query);
		}

		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		[ActiveIssue(6773, Configuration = TestProvName.AllClickHouse, ErrorMessage = "{ Key = 1, Max = False, Min = False } <> { Key = 1, Max = , Min =  }", Details = "no-declaration: ClickHouse aggregates the condition without the fold; UNKNOWN gives NULL instead of false")]
		public void MinMaxElementSelectorPredicates([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			var query =
				from t in table
				group (bool?)(t.Value == true) by t.Group into g
				orderby g.Key
				select new { g.Key, Max = g.Max(), Min = g.Min() };

			var expected =
				from t in NullableBoolTable.Data
				group (bool?)(t.Value == true) by t.Group into g
				orderby g.Key
				select new { g.Key, Max = g.Max(), Min = g.Min() };

			AreEqual(expected, query);

			var negated =
				from t in table
				group !t.Value by t.Group into g
				orderby g.Key
				select new { g.Key, Max = g.Max(), Min = g.Min() };

			var expectedNegated =
				from t in NullableBoolTable.Data
				group !t.Value by t.Group into g
				orderby g.Key
				select new { g.Key, Max = g.Max(), Min = g.Min() };

			AreEqual(expectedNegated, negated);
		}

		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void MinMaxSubqueryPredicates([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);
			using var outer = db.CreateLocalTable(Outer.Data);

			var query =
				from o in outer
				orderby o.Id
				select new
				{
					o.Id,
					EqTrue = table
						.Where(t => t.Group == o.Group)
						.Select(t => (bool?)(t.Value == true))
						.Max(),
					Not    = table
						.Where(t => t.Group == o.Group)
						.Max(t => !t.Value),
				};

			var result = query.ToArray();

			// Group 1 holds one NULL; group 99 has no rows.
			result.Length.ShouldBe(2);
			result[0].EqTrue.ShouldBe(false);
			result[0].Not.ShouldBeNull();
			result[1].EqTrue.ShouldBeNull();
			result[1].Not.ShouldBeNull();

			table
				.Where(t => t.Group == 1)
				.Select(t => (bool?)(t.Value == true))
				.Max()
				.ShouldBe(false);
		}

		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		public void MinMaxNullableBoolAllNull([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			table
				.Where(t => t.Group == 1)
				.Max(t => t.Value)
				.ShouldBeNull();

			table
				.Where(t => t.Group == 1)
				.Min(t => t.Value)
				.ShouldBeNull();

			table
				.Where(t => t.Group == 2)
				.Max(t => t.Value)
				.ShouldBe(false);

			table
				.Where(t => t.Group == 3)
				.Min(t => t.Value)
				.ShouldBe(true);

			table
				.Where(t => t.Group == 99)
				.Max(t => t.Value)
				.ShouldBeNull();
		}

		// A NOT NULL column cast to bool? keeps the plain fold: the IS NULL test is dropped.
		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		public void MinMaxBoolCastToNullable([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			var query =
				from t in table
				group t by t.Group into g
				orderby g.Key
				select new { g.Key, Min = g.Min(x => (bool?)x.Flag), Max = g.Max(x => (bool?)x.Flag) };

			var expected =
				from t in NullableBoolTable.Data
				group t by t.Group into g
				orderby g.Key
				select new { g.Key, Min = g.Min(x => (bool?)x.Flag), Max = g.Max(x => (bool?)x.Flag) };

			query
				.ToSqlQuery()
				.Sql
				.ToUpperInvariant()
				.ShouldNotContain("IS NULL");

			AreEqual(expected, query);
		}

		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		public void MaxNullableBoolPivot([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			var cells = table
				.GroupBy(t => t.Id > 0)
				.Select(g => g
					.Pivot(x => x.Group, new[] { 1, 2, 3, 4, 5 })
					.Cell(rows => rows.Max(x => x.Value), k => "G" + k.ToString(CultureInfo.InvariantCulture))
					.AsDictionary())
				.Single();

			cells["G1"].ShouldBeNull();
			cells["G2"].ShouldBe(false);
			cells["G3"].ShouldBe(true);
			cells["G4"].ShouldBe(true);
			cells["G5"].ShouldBeNull();
		}

		// Sybase has no nullable bit, and Access reads a NULL Yes/No value back as false.
		[Test]
		public void MaxNullableBoolFiltered([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableBoolTable.Data);

			var query =
				from t in table
				group t by t.Group into g
				orderby g.Key
				select new
				{
					g.Key,
					Max = g
						.Where(x => x.Id > 2)
						.Max(x => x.Value),
					Min = g
						.Where(x => x.Id > 2)
						.Min(x => x.Value),
				};

			var expected =
				from t in NullableBoolTable.Data
				group t by t.Group into g
				orderby g.Key
				select new
				{
					g.Key,
					Max = g
						.Where(x => x.Id > 2)
						.Max(x => x.Value),
					Min = g
						.Where(x => x.Id > 2)
						.Min(x => x.Value),
				};

			AreEqual(expected, query);
		}

		[Table]
		sealed class NotNullBoolTable
		{
			[PrimaryKey] public int  Id    { get; set; }
			[Column]     public int  Group { get; set; }
			[Column]     public bool Flag  { get; set; }

			public static readonly NotNullBoolTable[] Data =
			{
				new() { Id = 1, Group = 1, Flag = false },
			};
		}

		// A NOT NULL column read through LEFT JOIN is NULL for a row with no match.
		// Sybase: a bit column of a LEFT JOIN row with no match is 0, not NULL ([t].[Flag] IS NULL is false there).
		[Test]
		public void MaxBoolLeftJoin([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NotNullBoolTable.Data);
			using var outer = db.CreateLocalTable(Outer.Data);

			var query =
				from o in outer
				from t in table
					.Where(t => t.Group == o.Group)
					.DefaultIfEmpty()
				group t by o.Group into g
				orderby g.Key
				select new
				{
					g.Key,
					Max     = g.Max(x => (bool?)x!.Flag),
					Min     = g.Min(x => (bool?)x!.Flag),
					NotFlag = g.Max(x => !(bool?)x!.Flag),
				};

			var result = query.ToArray();

			result.Length.ShouldBe(2);
			result[0].Key.ShouldBe(1);
			result[0].Max.ShouldBe(false);
			result[0].Min.ShouldBe(false);
			result[0].NotFlag.ShouldBe(true);
			result[1].Key.ShouldBe(99);
			result[1].Max.ShouldBeNull();
			result[1].Min.ShouldBeNull();
			result[1].NotFlag.ShouldBeNull();
		}

		[Table]
		sealed class MaxEmptySetTable
		{
			[Column] public int Id    { get; set; }
			[Column] public int Value { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2588")]
		public async Task MaxAsyncOverEmptySetNullability([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<MaxEmptySetTable>())
			{ 
				await Assert.ThatAsync(() => db.GetTable<MaxEmptySetTable>()
					.Where(x => x.Id == 0)
					.Select(x => x.Value)
					.MaxAsync(),
					Throws.TypeOf<InvalidOperationException>());

				var value1 = await db.GetTable<MaxEmptySetTable>()
					.Where(x => x.Id == 0)
					.Select(x => Sql.ToNullable(x.Value))
					.MaxAsync();

				Assert.That(value1, Is.Null);

				var value2 = await db.GetTable<MaxEmptySetTable>()
					.Where(x => x.Id == 0)
					.Select(x => (int?)x.Value)
					.DefaultIfEmpty(0)
					.MaxAsync();

				Assert.That(value2, Is.Zero);

				var value3 = await db.GetTable<MaxEmptySetTable>()
					.Where(x => x.Id == 0)
					.Select(x => x.Value)
					.DefaultIfEmpty(5)
					.MaxAsync();

				Assert.That(value3, Is.EqualTo(5));
			}
		}
	}
}
