using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class MathFunctionTests : TestBase
	{
		[Test]
		public void Abs([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in from p in Types select Math.Abs(p.MoneyValue) where t > 0 select t,
				from t in from p in db.Types select Math.Abs(p.MoneyValue) where t > 0 select t);
		}

		[Test]
		public void Acos([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Acos((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Acos((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Asin([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Asin((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Asin((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Atan([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Atan((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Atan((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Atan2([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Atan2((double)p.MoneyValue / 15, 0) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Atan2((double)p.MoneyValue / 15, 0) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Ceiling1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Ceiling(-(p.MoneyValue + 1)) where t != 0 select t,
				from t in from p in db.Types select Math.Ceiling(-(p.MoneyValue + 1)) where t != 0 select t);
		}

		[Test]
		public void Ceiling2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Ceiling(p.MoneyValue) where t != 0 select t,
				from t in from p in db.Types select Math.Ceiling(p.MoneyValue) where t != 0 select t);
		}

		[Test]
		public void Cos([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Cos((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Cos((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Cosh([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Cosh((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Cosh((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Cot([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Sql.Cot((double)p.MoneyValue / 15)!.Value * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Sql.Cot((double)p.MoneyValue / 15)!.Value * 15) where t != 0.1 select t);
		}

		[Test]
		public void Degrees1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				t => t,
				from t in from p in Types select Math.Floor(Sql.Degrees(p.MoneyValue)!.Value) where t != 0.1m select t,
				from t in from p in db.Types select Math.Floor(Sql.Degrees(p.MoneyValue)!.Value) where t != 0.1m select t,
				comparer: DecimalComparerInstance);
		}

		[Test]
		public void Degrees2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Sql.Degrees((double)p.MoneyValue)!.Value where t != 0.1 select Math.Floor(t),
				from t in from p in db.Types select Sql.Degrees((double)p.MoneyValue)!.Value where t != 0.1 select Math.Floor(t));
		}

		[Test]
		public void Degrees3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Sql.Degrees((int)p.MoneyValue)!.Value where t != 0.1 select t,
				from t in from p in db.Types select Sql.Degrees((int)p.MoneyValue)!.Value where t != 0.1 select t);
		}

		sealed class DegreesValue
		{
			[PrimaryKey] public int     Id { get; set; }
			[Column    ] public decimal M  { get; set; }
		}

		// Sql.Degrees(int) returns int, so widened back to double it has no fraction. The bound is not integral: an integral
		// constant lets the comparison drop the widening before SQL is built (#6070).
		// These providers emulate Degrees inside an integer cast pair; Access emulates it too but drops the casts (#6070).
		// Elsewhere the engine's DEGREES decides: SQLite and DuckDB keep the fraction (#6072), SQL Server returns int.
		[Test]
		public void DegreesOfIntTruncates([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			var data = new[]
			{
				new DegreesValue { Id = 1, M = 1.5m },
				new DegreesValue { Id = 2, M = 2.5m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query =
				from d in t.Select(r => Sql.Degrees((int)r.M)!.Value)
				where d < 57.1
				select d;

			AssertQuery(query, EqualityComparer<int>.Default);

			// 114.59 truncates to 114 but rounds to 115
			var past =
				from d in t.Select(r => Sql.Degrees((int)r.M)!.Value)
				where d < 114.5
				select d;

			AssertQuery(past, EqualityComparer<int>.Default);
		}

		// The predicate is the exposed form: a projection converts the engine's float back to int, a comparison does not.
		// (int)1.5 is 1 and Sql.Degrees(1) is int 57, while SQLite and DuckDB compare DEGREES(1) = 57.29... with 57.
		[ActiveIssue(6072, Configurations = [TestProvName.AllSQLite, TestProvName.AllDuckDB],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "The engine's DEGREES keeps the fraction, so Degrees((int)M) = 57 matches no row; measured on SQLite.Classic, SQLite.MS and DuckDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6072")]
		// SQLite and DuckDB: the engine's DEGREES returns a float, so Degrees((int)M) = 57 matches no row; SQL Server 2022 is the control
		public void DegreesOfIntComparedInPredicate([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllSqlServer2022)] string context)
		{
			var data = new[]
			{
				new DegreesValue { Id = 1, M = 1.5m },
				new DegreesValue { Id = 2, M = 2.5m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var ids =
				from r in t
				where Sql.Degrees((int)r.M) == 57
				orderby r.Id
				select r.Id;

			ids
				.ToArray()
				.ShouldBe(new[] { 1 });
		}

		[Test]
		public void Exp([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Exp((double)p.MoneyValue)) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Exp((double)p.MoneyValue)) where t != 0.1 select t);
		}

		[ActiveIssue(6406, Configuration = ProviderName.SQLiteMS, ErrorMessage = "-8 <> -9",
			Details = "Floor of a negative decimal is off by one on Microsoft.Data.Sqlite; measured on SQLite.MS")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6406")]
		public void Floor([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(-(p.MoneyValue + 1)) where t != 0 select t,
				from t in from p in db.Types select Math.Floor(-(p.MoneyValue + 1)) where t != 0 select t);
		}

		[Test]
		public void Log([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Log((double)p.MoneyValue)) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Log((double)p.MoneyValue)) where t != 0.1 select t);
		}

		[Test]
		public void Log2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Log((double)p.MoneyValue, 2)) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Log((double)p.MoneyValue, 2)) where t != 0.1 select t);
		}

		[Test]
		public void Log10([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Log10((double)p.MoneyValue)) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Log10((double)p.MoneyValue)) where t != 0.1 select t);
		}

		[Test]
		public void Max([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in from p in Types select Math.Max(p.MoneyValue, 5.1m) where t != 0 select t,
				from t in from p in db.Types select Math.Max(p.MoneyValue, 5.1m) where t != 0 select t);
		}

		[Test]
		public void Min([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in from p in Types select Math.Min(p.MoneyValue, 5) where t != 0 select t,
				from t in from p in db.Types select Math.Min(p.MoneyValue, 5) where t != 0 select t);
		}

		[Test]
		public void Pow([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Pow((double)p.MoneyValue, 3)) where t != 0 select t,
				from t in from p in db.Types select Math.Floor(Math.Pow((double)p.MoneyValue, 3)) where t != 0 select t);
		}

		// Sybase: https://stackoverflow.com/questions/25281843
		[Test]
		public void PowDecimal([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Sql.Power(p.MoneyValue, 3)!.Value) where t != 0 select t,
				from t in from p in db.Types select Math.Floor(Sql.Power(p.MoneyValue, 3)!.Value) where t != 0 select t);
		}

		[Test]
		public void Round1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Round(p.MoneyValue) where t != 0 select t,
				from t in from p in db.Types select Math.Round(p.MoneyValue) where t != 0 select t);
		}

		[Test]
		public void Round2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Round((double)p.MoneyValue) where t != 0 select t,
				from t in from p in db.Types select Math.Round((double)p.MoneyValue) where t != 0 select t);
		}

		[Test]
		public void Round3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from t in from p in db.Types select Math.Round(p.MoneyValue, 1) where t != 0 && t != 7 select t;

			if (context.IsAnyOf(ProviderName.DB2))
				q = q.AsQueryable().Select(t => Math.Round(t, 1));

			AreEqualWithinDelta(
				from t in from p in Types select Math.Round(p.MoneyValue, 1) where t != 0 && t != 7 select t,
				q);
		}

		// The expected side rounds the decimal: .NET 11 changed Math.Round(double, digits) at midpoints -
		// Math.Round(6.55d, 1) is 6.5 there and 6.6 on .NET 10 - while the SQL ROUND generated for the double
		// still answers 6.6. The query keeps the double, so the Float ROUND translation stays covered. Same for
		// Round4Sql and Round11.
		[Test]
		public void Round4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in from p in    Types select (double)Math.Round(p.MoneyValue, 1) where t != 0 select Math.Round(t, 5),
				from t in from p in db.Types select Math.Round((double)p.MoneyValue, 1) where t != 0 select Math.Round(t, 5));
		}

		[Test]
		public void Round4Sql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in from p in    Types select (double)Math.Round(p.MoneyValue, 1) where t != 0 select Math.Round(t, 5),
				from t in from p in db.Types select Math.Round((double)p.MoneyValue, 1) where t != 0 select Sql.AsSql(Math.Round(t, 5)));
		}

		[Test]
		public void Round5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Round(p.MoneyValue, MidpointRounding.AwayFromZero) where t != 0 select t,
				from t in from p in db.Types select Math.Round(p.MoneyValue, MidpointRounding.AwayFromZero) where t != 0 select t);
		}

		[Test]
		public void Round6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Round((double)p.MoneyValue, MidpointRounding.AwayFromZero) where t != 0 select t,
				from t in from p in db.Types select Math.Round((double)p.MoneyValue, MidpointRounding.AwayFromZero) where t != 0 select t);
		}

		[Test]
		public void Round7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Round(p.MoneyValue, MidpointRounding.ToEven) where t != 0 select t,
				from t in from p in db.Types select Math.Round(p.MoneyValue, MidpointRounding.ToEven) where t != 0 select t);
		}

		[Test]
		public void Round8([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Round((double)p.MoneyValue, MidpointRounding.ToEven) where t != 0 select t,
				from t in from p in db.Types select Math.Round((double)p.MoneyValue, MidpointRounding.ToEven) where t != 0 select t);
		}

		[Test]
		public void Round9([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in from p in Types select Math.Round(p.MoneyValue, 1, MidpointRounding.AwayFromZero) where t != 0 select t,
				from t in from p in db.Types select Math.Round(p.MoneyValue, 1, MidpointRounding.AwayFromZero) where t != 0 select t);
		}

		[Test]
		public void Round10([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from t in from p in db.Types select Math.Round(p.MoneyValue, 1, MidpointRounding.ToEven) where t != 0 && t != 7 select t;

			if (context.IsAnyOf(ProviderName.DB2))
				q = q.AsQueryable().Select(t => Math.Round(t, 1, MidpointRounding.ToEven));

			AreEqualWithinDelta(
				from t in from p in Types select Math.Round(p.MoneyValue, 1, MidpointRounding.ToEven) where t != 0 && t != 7 select t,
				q);
		}

		[Test]
		public void Round11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in from p in    Types select (double)Math.Round(p.MoneyValue, 1, MidpointRounding.ToEven) where t != 0 select Math.Round(t, 5),
				from t in from p in db.Types select Math.Round((double)p.MoneyValue, 1, MidpointRounding.ToEven) where t != 0 select Math.Round(t, 5));
		}

		// TODO: implement other MidpointRounding values (and remove NUnit4001 suppress)
		[Test, QueryCacheTest]
#pragma warning disable NUnit4001
		public void Round12([DataSources(TestProvName.AllSQLite)] string context, [Values(MidpointRounding.AwayFromZero, MidpointRounding.ToEven)] MidpointRounding mp, [Values(1, 2)] int iteration)
#pragma warning restore NUnit4001
		{

			using var db = GetDataContext(context);
			var q = from t in from p in db.Types select Math.Round(p.MoneyValue, 1, mp) where t != 0 && t != 7 select t;

			if (context.IsAnyOf(ProviderName.DB2))
				q = q.AsQueryable().Select(t => Math.Round(t, 1, mp));

			var cacheMissCount = q.GetCacheMissCount();

			AreEqualWithinDelta(
				from t in from p in Types select Math.Round(p.MoneyValue, 1, mp) where t != 0 && t != 7 select t,
				q);

			if (iteration > 1)
				q.GetCacheMissCount().ShouldBe(cacheMissCount);
		}

		// AssertQuery's default comparer compares a decimal's public members, Scale included, so 2.5 <> 2.50.
		static readonly IEqualityComparer<decimal>  ByValue         = EqualityComparer<decimal>.Default;
		static readonly IEqualityComparer<decimal?> ByNullableValue = EqualityComparer<decimal?>.Default;

		// Rounds server-side to more digits than the column's declared scale, a no-op that a provider emulating
		// ROUND by scaling must not overflow on: MoneyValue is Decimal(6,2) on YDB, and 11.45 * 10^5 does not fit that.
		[Test]
		public void Round13([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from p in    Types where p.MoneyValue != 0 select Math.Round(p.MoneyValue, 5),
				from p in db.Types where p.MoneyValue != 0 select Sql.AsSql(Math.Round(p.MoneyValue, 5)));
		}

		// The widened intermediate must not leak into the result type: YQL arithmetic and IF reject
		// Decimal operands of different types.
		[Test]
		public void Round14([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sum =
				from p in db.Types
				where p.MoneyValue != 0
				orderby p.ID
				select Sql.AsSql(Math.Round(p.MoneyValue, 5) + p.MoneyValue);

			AssertQueryWithinDelta(sum);

			var condition =
				from p in db.Types
				where p.MoneyValue != 0
				orderby p.ID
				select Sql.AsSql(p.ID > 2 ? Math.Round(p.MoneyValue, 5) : p.MoneyValue);

			AssertQueryWithinDelta(condition);
		}

		[Test]
		public void Round15([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var away =
				from p in db.Types
				where p.MoneyValue != 0
				orderby p.ID
				select Sql.AsSql(Sql.Round(p.MoneyValue, 5) + p.MoneyValue);

			AssertQueryWithinDelta(away);

			var even =
				from p in db.Types
				where p.MoneyValue != 0
				orderby p.ID
				select Sql.AsSql(Sql.RoundToEven(p.MoneyValue, 5) + p.MoneyValue);

			AssertQueryWithinDelta(even);
		}

		sealed class DivisionOffer
		{
			[PrimaryKey                       ] public int     Id      { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal Payment { get; set; }
			[Column(Precision = 18, Scale = 0)] public decimal Units   { get; set; }
		}

		// The quotient must not be cast to the dividend column's scale: 354.90 / 1000 is 0.3549, not 0.35.
		[ActiveIssue(6374, Configuration = TestProvName.AllClickHouse,
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be empty but had",
			Details = "The quotient is cast to the dividend's scale 2, so 0.3549 passes <= 0.35; measured on ClickHouse.Driver and ClickHouse.Octonica")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6374")]
		// Control is SQLite.MS only: SQLite.Classic divides the integer Units column as integers (0, not 0.25), unrelated to this issue.
		public void DecimalDivisionKeepsQuotientScale([IncludeDataSources(true, TestProvName.AllClickHouse, ProviderName.SQLiteMS)] string context)
		{
			var data = new[]
			{
				new DivisionOffer { Id = 1, Payment = 354.90m, Units = 1m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var income  = 1000m;
			var divisor = 4m;

			var ids = t
				.Where(o => o.Payment / income <= 0.35m)
				.Select(o => o.Id)
				.ToArray();

			ids.ShouldBeEmpty();

			var quotient = t
				.Select(o => Sql.AsSql(o.Payment / income))
				.Single();

			quotient.ShouldBeInRange(0.35489m, 0.35491m);

			// a scale-0 dividend must not collapse a ratio below 1 to 0
			var ratio = t
				.Select(o => Sql.AsSql(o.Units / divisor))
				.Single();

			ratio.ShouldBeInRange(0.2499m, 0.2501m);
		}

		sealed class DivisionOrder
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column    ] public decimal Total { get; set; }
			[Column    ] public int     Units { get; set; }
		}

		// Total / (Units + freeUnits) is 1000 / 10 = 100; losing the divisor's parentheses gives 1000 / 5 + 5 = 205.
		[ActiveIssue(6376, Configuration = TestProvName.AllClickHouse,
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "The divisor's parentheses are dropped, so the filter sees 205 instead of 100; measured on ClickHouse.Driver and ClickHouse.Octonica")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6376")]
		// ClickHouse: the divisor's parentheses are dropped, so Total / (Units + n) is sent as Total / Units + n; SQLite is the control
		public void DecimalDivisionKeepsDivisorGrouping([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new[]
			{
				new DivisionOrder { Id = 1, Total = 1000m, Units = 5 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var freeUnits = 5;

			var ids = t
				.Where(o => o.Total / (o.Units + freeUnits) < 150m)
				.Select(o => o.Id)
				.ToArray();

			ids.ShouldBe(new[] { 1 });

			var quotient = t
				.Select(o => Sql.AsSql(o.Total / (o.Units + freeUnits)))
				.Single();

			quotient.ShouldBeInRange(99.99m, 100.01m);
		}

		sealed class ModuloPayment
		{
			[PrimaryKey                       ] public int     Id     { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal Amount { get; set; }
		}

		// A fractional left operand must keep its fraction: 10.75 % 1 is 0.75, not Mod(Int(10.75), 1) = 0.
		[ActiveIssue(6384, Configuration = TestProvName.AllDB2,
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2]{1}but was",
			Details = "Mod(Int(AMOUNT), 1) drops the fraction, so 10.75 % 1 = 0 matches; measured on DB2")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6384")]
		// DB2: % on a fractional left operand renders MOD(INT(left), right) and drops the fraction; DuckDB is the control, SQLite's % truncates
		public void ModuloFractionalLeftOperand([IncludeDataSources(true, TestProvName.AllDB2, TestProvName.AllDuckDB)] string context)
		{
			var data = new[]
			{
				new ModuloPayment { Id = 1, Amount = 10.75m },
				new ModuloPayment { Id = 2, Amount = 11m    },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var whole = t
				.Where(p => p.Amount % 1 == 0)
				.Select(p => p.Id)
				.ToArray();

			whole.ShouldBe(new[] { 2 });

			var fractions = t
				.OrderBy(p => p.Id)
				.Select(p => Sql.AsSql(p.Amount % 1))
				.ToArray();

			fractions.ShouldBe(new[] { 0.75m, 0m });
		}

		// Access spells % as MOD, which binds tighter than + and - and evaluates left to right, so a sum, a difference or
		// another MOD as its operand needs its own parentheses; ^ binds tighter still, so a MOD operand of ^ needs them too.
		[Test]
		public void ModuloOperandKeepsItsGrouping([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sum = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID + 5) % 3));

			AssertQuery(sum);

			var difference = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((100 - p.ID) % 3));

			AssertQuery(difference);

			var moduloOfDifference = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(100 - p.ID % 3));

			AssertQuery(moduloOfDifference);

			var nestedModulo = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID + 20) % ((p.ID * 5 + 3) % 5)));

			AssertQuery(nestedModulo);

			var moduloOfProduct = db.Types
				.Where(p => p.ID > 0)
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID + 20) % (p.ID * 3)));

			AssertQuery(moduloOfProduct);

			var powerOfModulo = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(p.ID % 3, 2)));

			AssertQuery(powerOfModulo);

			var moduloAsExponent = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(2, p.ID % 3)));

			AssertQuery(moduloAsExponent);
		}

		// C# integer division truncates toward zero; a dialect whose / returns a decimal or a float must not hand back the
		// fraction (rounded on read), and the quotient's text has no decimal places
		[Test]
		public void IntegerDivisionTruncates([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var positive = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID * 7 + 1) / 2));

			AssertQuery(positive);

			var negativeDividend = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID * -7 - 1) / 2));

			AssertQuery(negativeDividend);

			var negativeDivisor = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID * 7 + 1) / (p.ID - 100)));

			AssertQuery(negativeDivisor);

			var wide = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(((long)p.ID * 9 + 2) / 4));

			AssertQuery(wide);

			var unsigned = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(((uint)p.ID * 7 + 1) / 2));

			AssertQuery(unsigned);

			var unsignedWide = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(((ulong)p.ID * 9 + 2) / 4));

			AssertQuery(unsignedWide);

			// exact only when ID * 9 + 2 is a multiple of 4: a fractional ulong quotient would make every row match
			var unsignedWideInWhere = db.Types
				.Where(p => ((ulong)p.ID * 9 + 2) / 4 * 4 == (ulong)p.ID * 9 + 2)
				.OrderBy(p => p.ID)
				.Select(p => p.ID);

			AssertQuery(unsignedWideInWhere);

			// the scale of a decimal quotient depends on the dividend's precision, so a bare one has its own case
			var unsignedWideBareInWhere = db.Types
				.Where(p => (ulong)p.ID / 4 * 4 == (ulong)p.ID)
				.OrderBy(p => p.ID)
				.Select(p => p.ID);

			AssertQuery(unsignedWideBareInWhere);

			var nullable = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(((int?)p.ID * 7 + 1) / 2));

			AssertQuery(nullable);

			var divisor = 4;

			var parameterDivisor = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID * 9 + 2) / divisor));

			AssertQuery(parameterDivisor);

			var minusOne = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((p.ID * 7 + 1) / -1));

			AssertQuery(minusOne);

			// exact only when the dividend is even: a fractional quotient would make every row match
			var inWhere = db.Types
				.Where(p => (p.ID * 7 + 1) / 2 * 2 == p.ID * 7 + 1)
				.OrderBy(p => p.ID)
				.Select(p => p.ID);

			AssertQuery(inWhere);

			var text = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(((p.ID * 7 + 1) / 2).ToString()));

			AssertQuery(text);

			// a division with a fractional operand stays fractional (within a relative delta: Sybase's decimal division
			// is off in the last digits)
			var fractionalDouble = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(p.ID / 2.0));

			AssertQueryWithinDelta(fractionalDouble);

			var fractionalDecimal = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((decimal)p.ID / 2));

			AssertQueryWithinDelta(fractionalDecimal);
		}

		// a quotient with more digits than the division keeps must be truncated before it is rounded (Access divides as
		// double; Informix computes a ulong in a DECIMAL of 16 digits)
		[Test]
		public void LargeUnsignedDivisionTruncates([DataSources(TestProvName.AllAccess, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(((ulong)p.ID + 9223372036854775000UL) / 2));

			AssertQuery(query);
		}

		// SUM of a 64-bit integer is a decimal on some servers; the sum is 15, and 15 / 2 is 7 only when it truncates (native
		// Access and a Jet MDB have no 64-bit integer column)
		[Test]
		public void IntegerDivisionOfLongSumTruncates([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NullableIntegerData);

			var query = tb
				.GroupBy(t => t.G)
				.Where(g => g.Sum(t => t.L) / 2 == 7)
				.Select(g => g.Key);

			AssertQuery(query);
		}

		sealed class NullableIntegerTable
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int  G  { get; set; }
			[Column]     public long L  { get; set; }
			[Column]     public int? N  { get; set; }
		}

		static readonly NullableIntegerTable[] NullableIntegerData =
		[
			new() { Id = 1, G = 1, L = 4, N = 7    },
			new() { Id = 2, G = 1, L = 5, N = null },
			new() { Id = 3, G = 1, L = 6, N = 9    },
		];

		// a NULL operand stays NULL through a rewritten ~, and a comparison sees it as nullable (Access has no 64-bit integer
		// for an unsigned ~: #6469)
		[Test]
		public void UnsignedNegationKeepsNull([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NullableIntegerData);

			var not = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(~(uint?)t.N));

			AssertQuery(not);

			var notIsNull = tb
				.Where(t => (~(uint?)t.N) == null)
				.Select(t => t.Id);

			AssertQuery(notIsNull);
		}

		// a NULL dividend stays NULL through the truncating division, and a comparison sees it as nullable
		[Test]
		public void UnsignedDivisionKeepsNull([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var unsignedQuotient = db.Parent
				.OrderBy(p => p.ParentID)
				.Select(p => Sql.AsSql((ulong?)p.Value1 / 2));

			AssertQuery(unsignedQuotient);

			var otherQuotient = db.Parent
				.Where(p => (ulong?)p.Value1 / 2 != 1)
				.OrderBy(p => p.ParentID)
				.Select(p => p.ParentID);

			AssertQuery(otherQuotient);
		}

		// a division over an outer-joined column is nullable through its operand, so the negated comparison keeps the
		// parent whose child is missing (AreEqual with an explicit expected: the in-memory side would dereference the
		// missing child)
		[Test]
		public void IntegerDivisionOverOuterJoinIsNullable([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where !(c.ChildID / 2 == 10)
				select p.ParentID;

			var expected =
				from p in Parent
				from c in Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where c == null || c.ChildID / 2 != 10
				select p.ParentID;

			AreEqual(expected, query, allowEmpty: false);
		}

		sealed class DecimalStoredIntegerTable
		{
			[PrimaryKey]                                                     public int Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 0)] public int X  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 0)] public int X2 { get; set; }
		}

		static readonly DecimalStoredIntegerTable[] DecimalStoredIntegerData =
		[
			new() { Id = 1, X = -7, X2 = 2 },
			new() { Id = 2, X =  7, X2 = 2 },
			new() { Id = 3, X =  9, X2 = 2 },
			new() { Id = 4, X = -9, X2 = 2 },
			new() { Id = 5, X =  3, X2 = 2 },
		];

		// an int member stored in a DECIMAL column divides as an integer: the server must not keep, round or floor the
		// fraction, whatever the operand's shape (ClickHouse cannot create the table: #6470)
		[Test]
		public void DecimalStoredIntegerDivisionTruncates([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalStoredIntegerData);

			var bare = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(t.X / 2));

			AssertQuery(bare);

			var bareInWhere = tb
				.Where(t => t.X / 2 == -3)
				.OrderBy(t => t.Id)
				.Select(t => t.Id);

			AssertQuery(bareInWhere);

			// a captured divisor is a parameter that takes the column's storage type too
			var two = 2;

			var byParameter = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(t.X / two));

			AssertQuery(byParameter);

			var sum = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql((t.X + 1) / 2));

			AssertQuery(sum);

			var negated = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(-t.X / 2));

			AssertQuery(negated);

			var abs = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(Math.Abs(t.X) / 2));

			AssertQuery(abs);

			var divisor = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(60 / t.X));

			AssertQuery(divisor);

			var bothStored = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(t.X / t.X2));

			AssertQuery(bothStored);

			var conditional = tb
				.Where(t => (t.Id > 1 ? t.X : t.X2) / 2 == 3)
				.Select(t => t.Id);

			AssertQuery(conditional);

			var coalesce = tb
				.Where(t => ((t.Id > 1 ? (int?)t.X : null) ?? t.X2) / 2 == 3)
				.Select(t => t.Id);

			AssertQuery(coalesce);

			// the sum is 3: C# gives 1 where a fractional division gives 1.5
			var total = tb
				.GroupBy(t => 1)
				.Select(g => Sql.AsSql(g.Sum(t => t.X) / 2))
				.Single();

			total.ShouldBe(1);
		}

		// the stored member is in the second branch of a set operation only (ClickHouse cannot create the table: #6470; YDB
		// takes no Int32 and Decimal branches in one column)
		[Test]
		public void DecimalStoredIntegerDivisionOfSecondBranchTruncates([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalStoredIntegerData);

			var query = tb
				.Select(t => new { Key = t.Id, Value = t.Id })
				.Concat(tb.Select(t => new { Key = t.Id + 100, Value = t.X }))
				.Where(t => t.Value / 2 == 3)
				.Select(t => t.Key);

			AssertQuery(query);
		}

		// the stored type is found behind the CTE's field (ClickHouse cannot create the table: #6470)
		[Test]
		public void DecimalStoredIntegerDivisionThroughCteTruncates([CteContextSource(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalStoredIntegerData);

			var query = tb
				.Select(t => new { t.Id, t.X })
				.AsCte()
				.Where(t => t.X / 2 == 3)
				.Select(t => t.Id);

			AssertQuery(query);
		}

		// the stored type is found behind a scalar sub-query (SQLite, which divides the stored whole number as an integer, is the
		// control)
		[Test]
		public void DecimalStoredIntegerDivisionOfSubQueryTruncates([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalStoredIntegerData);

			var query = tb
				.Where(t => tb.Where(i => i.Id == t.Id).Select(i => i.X).First() / 2 == 3)
				.Select(t => t.Id);

			AssertQuery(query);
		}

		// the cast of the sub-query's column leaves the other uses of the same column alone, and a DISTINCT sub-query sorted by
		// it stays valid
		[Test]
		public void DecimalStoredIntegerDivisionOfSubQueryKeepsOtherUses([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalStoredIntegerData);

			var filtered = tb
				.Where(t => tb.Where(i => i.X == t.X && i.X != 100).Select(i => i.X).First() / 2 == 3)
				.Select(t => new { t.Id, t.X });

			AssertQuery(filtered);

			var distinct = tb
				.Where(t => tb.Where(i => i.X <= t.X).Select(i => i.X).Distinct().OrderByDescending(x => x).First() / 2 == 3)
				.Select(t => t.Id);

			AssertQuery(distinct);
		}

		// every branch of the set operation is cast, not only the first (linq2db builds no correlated set operation for DB2)
		[Test]
		public void DecimalStoredIntegerDivisionOfUnionSubQueryTruncates([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalStoredIntegerData);

			var union = tb
				.Where(t => tb.Where(i => i.Id == t.Id && i.X < 0).Select(i => i.X).Concat(tb.Where(i => i.Id == t.Id && i.X > 0).Select(i => i.X)).First() / 2 == 3)
				.Select(t => t.Id);

			AssertQuery(union);
		}

		[Table("DoubleStoredIntegerTable")]
		sealed class DoubleStoredIntegerTable
		{
			[PrimaryKey]                         public int Id { get; set; }
			[Column(DataType = DataType.Double)] public int D  { get; set; }
		}

		// seeds the table: several providers refuse to write an int value to a double parameter
		[Table("DoubleStoredIntegerTable")]
		sealed class DoubleStoredIntegerSource
		{
			[PrimaryKey] public int    Id { get; set; }
			[Column]     public double D  { get; set; }
		}

		static readonly DoubleStoredIntegerSource[] DoubleStoredIntegerData =
		[
			new() { Id = 1, D = -7 },
			new() { Id = 2, D =  7 },
		];

		[Test]
		public void DoubleStoredIntegerDivisionTruncates([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable(DoubleStoredIntegerData);

			var tb = db.GetTable<DoubleStoredIntegerTable>();

			var projected = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(t.D / 2));

			AssertQuery(projected);

			var filtered = tb
				.Where(t => t.D / 2 == -3)
				.OrderBy(t => t.Id)
				.Select(t => t.Id);

			AssertQuery(filtered);
		}

		[Table("DoubleStoredIntegerTable")]
		sealed class DoubleStoredUnsignedTable
		{
			[PrimaryKey]                         public int   Id { get; set; }
			[Column(DataType = DataType.Double)] public ulong D  { get; set; }
		}

		// PostgreSQL's DIV, which divides a ulong, takes no double precision argument
		[Test]
		public void DoubleStoredIntegerDivisionOfUnsignedLongTruncates([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<DoubleStoredIntegerSource>(
			[
				new() { Id = 1, D = 7 },
				new() { Id = 2, D = 9 },
			]);

			var query = db.GetTable<DoubleStoredUnsignedTable>()
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(t.D / 2));

			AssertQuery(query);
		}

		// the integer-storage cast reaches only a value that comes from an integer member stored as a non-integer type: an
		// operand that reads such storage under an integer cast, in a condition's test or in a COUNT gains no cast (two
		// providers whose division goes through the base path, where the cast count of the text is stable)
		[Test]
		public void IntegerDivisionLeavesOtherOperandsUncast([IncludeDataSources(TestProvName.AllSqlServer2022, TestProvName.PostgreSQL16)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalStoredIntegerData);

			var casted = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql((long)t.X / 2));

			var castedSql = casted
				.ToSqlQuery()
				.Sql;

			AssertQuery(casted);

			var castOnlySql = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql((long)t.X))
				.ToSqlQuery()
				.Sql;

			CountCasts(castedSql)
				.ShouldBe(CountCasts(castOnlySql), castedSql);

			CountCasts(castOnlySql)
				.ShouldBe(1, castOnlySql);

			var condition = tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql((t.X > 5 ? 1 : 2) / 2));

			var conditionSql = condition
				.ToSqlQuery()
				.Sql;

			AssertQuery(condition);
			CountCasts(conditionSql)
				.ShouldBe(0, conditionSql);

			var counted = tb
				.GroupBy(t => t.X2)
				.OrderBy(g => g.Key)
				.Select(g => Sql.AsSql(g.Count(t => t.X > 0) / 2));

			var countedSql = counted
				.ToSqlQuery()
				.Sql;

			AssertQuery(counted);
			CountCasts(countedSql)
				.ShouldBe(0, countedSql);

			static int CountCasts(string sql)
				=> sql.Split(["CAST("], StringSplitOptions.None).Length + sql.Split(["::"], StringSplitOptions.None).Length - 2;
		}

		// a decimal division nested in another: the inner one is already a REAL division on SQLite, so its result is not
		// cast again
		[Test]
		public void NestedDecimalDivisionIsCastOnce([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql((decimal)p.ID / 10 / 2));

			var sql = query
				.ToSqlQuery()
				.Sql;

			AssertQueryWithinDelta(query);

			sql
				.Split(["AS Float"], StringSplitOptions.None)
				.Length
				.ShouldBe(2, sql);
		}

		// TimeOfDay divides integer nanoseconds by 100 in a division typed as a float: no integer division, so the
		// ClickHouse / stays / and gains no intDiv
		[Test]
		public void FractionalDivisionOfIntegerOperandsStaysDivision([IncludeDataSources(true, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(p.DateTimeValue.TimeOfDay));

			AssertQuery(query);

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("/ 100", Case.Sensitive, sql);
			sql.ShouldNotContain("intDiv", Case.Insensitive, sql);
		}

		// Access evaluates ^ before every other arithmetic operator, negation included, so a product, a sum, a difference or
		// a negation as its operand needs its own parentheses.
		[Test]
		public void PowerOperandKeepsItsGrouping([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var powerOfProduct = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(p.ID * 2, 2)));

			AssertQuery(powerOfProduct);

			var powerOfSum = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(p.ID + 1, 2)));

			AssertQuery(powerOfSum);

			var powerOfDifference = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(100 - p.ID, 2)));

			AssertQuery(powerOfDifference);

			var powerOfNegation = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(-p.ID, 2)));

			AssertQuery(powerOfNegation);

			var negatedPower = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(-Math.Pow(p.ID, 2)));

			AssertQuery(negatedPower);

			var negativeExponent = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(p.ID, -1)));

			AssertQuery(negativeExponent);

			// Access reads -2 ^ x as (-2) ^ x, so a negated power with a literal base needs its own parentheses
			var negatedLiteralBase = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(-Math.Pow(2, p.ID)));

			AssertQuery(negatedLiteralBase);
		}

		[Test]
		[ActiveIssue(6341, Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Base for POWER cannot be negative if exponent is not an integral value",
			Details = "Firebird refuses a negative base when the exponent is cast to DOUBLE PRECISION, whatever its value.")]
		public void PowerOfNegativeBaseKeepsItsGrouping([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var negativeBase = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(-2, p.ID % 3 + 1)));

			AssertQuery(negativeBase);
		}

		// Access evaluates ^ left to right, so a power as the exponent needs its own parentheses.
		[Test]
		public void PowerOfPowerKeepsItsGrouping([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var powerAsExponent = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(2, Math.Pow(p.ID % 3 + 1, 2))));

			AssertQuery(powerAsExponent);

			var powerAsBase = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Math.Pow(Math.Pow(p.ID % 3 + 1, 2), 3)));

			AssertQuery(powerAsBase);

			// a decimal power reaches the exponent wrapped in casts that Access drops only after translation
			var decimalPowerAsExponent = db.Types
				.OrderBy(p => p.ID)
				.Select(p => Sql.AsSql(Sql.Power(2m, Sql.Power((decimal)(p.ID % 3 + 1), 2m))));

			AssertQuery(decimalPowerAsExponent);

			// a nullability wrapper around the exponent reaches the builder and renders as its operand
			var notNullPowerAsExponent = db.Parent
				.Where(p => p.Value1 != null)
				.OrderBy(p => p.ParentID)
				.Select(p => Sql.AsSql(Sql.Power(2.0, Sql.AsNotNull(Sql.Power((double?)(p.Value1 % 3 + 1), 2.0)))));

			AssertQuery(notNullPowerAsExponent);
		}

		// A non-constant precision must not cost the value its fractional digits.
		// DuckDB rejects ROUND(DECIMAL, INTEGER) with a non-constant precision.
		// Expected comes from the in-memory rows: Sybase's values arrive through double, so on .NET 11 a loaded
		// 11.45 is no longer a midpoint client-side and rounds up, while the server rounds 11.45 to even.
		[ActiveIssue(6100, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException",
			ErrorMessage = "ROUND(DECIMAL, INTEGER) with non-constant precision is not supported",
			Details = "DuckDB rejects a non-constant precision for ROUND over a decimal; measured on DuckDB")]
		[Test]
		public void Round16([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AreEqualWithinDelta(
				from p in    Types where p.MoneyValue != 0 select Math.Round(p.MoneyValue, p.ID % 2 + 2),
				from p in db.Types where p.MoneyValue != 0 select Sql.AsSql(Math.Round(p.MoneyValue, p.ID % 2 + 2)));

			AreEqualWithinDelta(
				from p in    Types where p.MoneyValue != 0 select Math.Round(p.MoneyValue, p.ID % 2 + 1),
				from p in db.Types where p.MoneyValue != 0 select Sql.AsSql(Math.Round(p.MoneyValue, p.ID % 2 + 1)));
		}

		sealed class RoundNearLimit
		{
			[PrimaryKey                       ] public int     Id    { get; set; }
			[Column(Precision = 34, Scale = 2)] public decimal D34s2 { get; set; }
			[Column(Precision = 35, Scale = 2)] public decimal D35s2 { get; set; }
			[Column(Precision = 35, Scale = 6)] public decimal D35s6 { get; set; }
			[Column(Precision =  4, Scale = 4)] public decimal D4s4  { get; set; }
		}

		// Near the 35-digit limit the widened intermediate must not cost the value its fractional digits,
		// and a type with no integer digits still needs one for 10^p.
		[Test]
#pragma warning disable NUnit4001
		public void Round17([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundNearLimit { Id = 1, D34s2 =  1.75m, D35s2 =  1.75m, D35s6 =  1.114951m, D4s4 =  0.1234m },
				new RoundNearLimit { Id = 2, D34s2 = -2.35m, D35s2 = -2.35m, D35s6 =  1.125001m, D4s4 =  0.1250m },
				new RoundNearLimit { Id = 3, D34s2 = 11.45m, D35s2 = 11.45m, D35s6 = -1.114951m, D4s4 = -0.1250m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query =
				from r in t
				orderby r.Id
				select new
				{
					r.Id,
					R34 = Sql.AsSql(Math.Round(r.D34s2, 2, mp)),
					R35 = Sql.AsSql(Math.Round(r.D35s2, 5, mp)),
					R6  = Sql.AsSql(Math.Round(r.D35s6, 2, mp)),
					R4  = Sql.AsSql(Math.Round(r.D4s4,  2, mp)),
				};

			AssertQuery(query);
		}

		sealed class RoundNegative
		{
			[PrimaryKey                      ] public int     Id { get; set; }
			[Column(Precision = 6, Scale = 2)] public decimal D  { get; set; }
		}

		// A negative precision rounds left of the point: the intermediate keeps the integer digits and gains scale.
		[Test]
		public void Round18([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new RoundNegative { Id = 1, D =  1234.56m },
				new RoundNegative { Id = 2, D =  1234.96m },
				new RoundNegative { Id = 3, D = -1234.96m },
				new RoundNegative { Id = 4, D =  1225.00m },
				new RoundNegative { Id = 5, D = -1225.00m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Away = Sql.AsSql(Sql.Round(r.D, -1)),
					Even = Sql.AsSql(Sql.RoundToEven(r.D, -1)),
				})
				.ToArray();

			result
				.Select(r => r.Away)
				.ShouldBe(new decimal?[] { 1230m, 1230m, -1230m, 1230m, -1230m });
			result
				.Select(r => r.Even)
				.ShouldBe(new decimal?[] { 1230m, 1230m, -1230m, 1220m, -1220m });
		}

		// A precision below the scale still needs a digit more than the type has: 1234.56 * 10^1 does not fit Decimal(6,2).
		[Test]
#pragma warning disable NUnit4001
		public void Round21([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundNegative { Id = 1, D =  1234.56m },
				new RoundNegative { Id = 2, D = -1234.55m },
				new RoundNegative { Id = 3, D =  1000.05m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query =
				from r in t
				orderby r.Id
				select new
				{
					r.Id,
					R    = Sql.AsSql(Math.Round(r.D, 1, mp)),
					Sum  = Sql.AsSql(Math.Round(r.D, 1, mp) + r.D),
					Cond = Sql.AsSql(r.Id > 2 ? Math.Round(r.D, 1, mp) : r.D),
				};

			AssertQuery(query);
		}

		sealed class RoundNegativeNearLimit
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column(Precision = 35, Scale = 2)] public decimal D  { get; set; }
		}

		// A negative precision on a type with no spare digits must still gain the scale 10^p needs.
		[Test]
		public void Round19([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new RoundNegativeNearLimit { Id = 1, D =  1234.56m },
				new RoundNegativeNearLimit { Id = 2, D =  1499.99m },
				new RoundNegativeNearLimit { Id = 3, D =  2500.00m },
				new RoundNegativeNearLimit { Id = 4, D = -2500.00m },
				new RoundNegativeNearLimit { Id = 5, D =  3500.00m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Away = Sql.AsSql(Sql.Round(r.D, -3)),
					Even = Sql.AsSql(Sql.RoundToEven(r.D, -3)),
				})
				.ToArray();

			result
				.Select(r => r.Away)
				.ShouldBe(new decimal?[] { 1000m, 1000m, 3000m, -3000m, 4000m });
			result
				.Select(r => r.Even)
				.ShouldBe(new decimal?[] { 1000m, 1000m, 2000m, -2000m, 4000m });
		}

		sealed class RoundNegativeDynamic
		{
			[PrimaryKey                      ] public int     Id { get; set; }
			[Column(Precision = 6, Scale = 2)] public decimal D  { get; set; }
			[Column                          ] public int     P  { get; set; }
		}

		// A negative precision that is not a constant must still get the scale 10^p needs.
		[Test]
		public void Round20([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new RoundNegativeDynamic { Id = 1, D =  1234.56m, P = -1 },
				new RoundNegativeDynamic { Id = 2, D =  1249.60m, P = -2 },
				new RoundNegativeDynamic { Id = 3, D =  1234.96m, P = -1 },
				new RoundNegativeDynamic { Id = 4, D =  1225.00m, P = -1 },
				new RoundNegativeDynamic { Id = 5, D =  1234.56m, P = -3 },
				new RoundNegativeDynamic { Id = 6, D = -2500.00m, P = -3 },
				new RoundNegativeDynamic { Id = 7, D =  4999.99m, P = -4 },
				new RoundNegativeDynamic { Id = 8, D =  9999.99m, P =  3 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Away = Sql.AsSql(Sql.Round(r.D, r.P)),
					Even = Sql.AsSql(Sql.RoundToEven(r.D, r.P)),
				})
				.ToArray();

			result
				.Select(r => r.Away)
				.ShouldBe(new decimal?[] { 1230m, 1200m, 1230m, 1230m, 1000m, -3000m, 0m, 9999.99m });
			result
				.Select(r => r.Even)
				.ShouldBe(new decimal?[] { 1230m, 1200m, 1230m, 1220m, 1000m, -2000m, 0m, 9999.99m });
		}

		sealed class RoundDynamicNoIntegerDigits
		{
			[PrimaryKey                      ] public int     Id { get; set; }
			[Column(Precision = 4, Scale = 4)] public decimal D  { get; set; }
			[Column                          ] public int     P  { get; set; }
		}

		// A non-constant precision may reach the source scale, and 10^scale needs an integer digit the type lacks.
		[Test]
		public void Round22([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new RoundDynamicNoIntegerDigits { Id = 1, D =  0.1234m, P =  4 },
				new RoundDynamicNoIntegerDigits { Id = 2, D =  0.1250m, P =  5 },
				new RoundDynamicNoIntegerDigits { Id = 3, D =  0.1250m, P =  2 },
				new RoundDynamicNoIntegerDigits { Id = 4, D = -0.1235m, P =  3 },
				new RoundDynamicNoIntegerDigits { Id = 5, D =  0.1234m, P = -1 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Away = Sql.AsSql(Sql.Round(r.D, r.P)),
					Even = Sql.AsSql(Sql.RoundToEven(r.D, r.P)),
				})
				.ToArray();

			result
				.Select(r => r.Away)
				.ShouldBe(new decimal?[] { 0.1234m, 0.125m, 0.13m, -0.124m, 0m });
			result
				.Select(r => r.Even)
				.ShouldBe(new decimal?[] { 0.1234m, 0.125m, 0.12m, -0.124m, 0m });
		}

		sealed class RoundNegativeDynamicWide
		{
			[PrimaryKey                        ] public int     Id    { get; set; }
			[Column(Precision = 22, Scale =  9)] public decimal D22s9 { get; set; }
			[Column(Precision = 35, Scale =  2)] public decimal D35s2 { get; set; }
			[Column                            ] public int     P     { get; set; }
		}

		// A wide type has no room for both the integer digits a positive precision needs and the scale a negative
		// one needs: a negative precision gets a type of its own, and one no type can hold fails instead of misrounding.
		[Test]
		public void Round23([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new RoundNegativeDynamicWide { Id = 1, D22s9 =  149999.999999999m, D35s2 = 1234.96m, P =  -5 },
				new RoundNegativeDynamicWide { Id = 2, D22s9 = -250000.000000000m, D35s2 = 1234.96m, P =  -5 },
				new RoundNegativeDynamicWide { Id = 3, D22s9 = 14999999999.5m,     D35s2 = 1234.96m, P = -10 },
				new RoundNegativeDynamicWide { Id = 4, D22s9 = 1234567.891m,       D35s2 = 1234.96m, P = -13 },
				new RoundNegativeDynamicWide { Id = 5, D22s9 = 1234.565m,          D35s2 = 1234.96m, P =   2 },
				new RoundNegativeDynamicWide { Id = 6, D22s9 = 1234.565m,          D35s2 = 1234.96m, P =   0 },
				new RoundNegativeDynamicWide { Id = 7, D22s9 = 12.5m,              D35s2 = 1234.96m, P =  12 },
				new RoundNegativeDynamicWide { Id = 8, D22s9 = 1000000000000.5m,   D35s2 = 1234.96m, P = -14 },
				new RoundNegativeDynamicWide { Id = 9, D22s9 = -9999999999999.5m,  D35s2 = 1234.96m, P = -20 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Away = Sql.AsSql(Sql.Round(r.D22s9, r.P)),
					Even = Sql.AsSql(Sql.RoundToEven(r.D22s9, r.P)),
				})
				.ToArray();

			result
				.Select(r => r.Away)
				.ShouldBe(new decimal?[] { 100000m, -300000m, 10000000000m, 0m, 1234.57m, 1235m, 12.5m, 0m, 0m });
			result
				.Select(r => r.Even)
				.ShouldBe(new decimal?[] { 100000m, -200000m, 10000000000m, 0m, 1234.56m, 1235m, 12.5m, 0m, 0m });

			var nullPrecision = t
				.Select(r => Sql.AsSql(Sql.Round(r.D22s9, r.Id > 0 ? null : r.P)))
				.ToArray();

			nullPrecision.ShouldAllBe(v => v == null);

			Action act = () => t
				.Where(r => r.P < 0)
				.Select(r => Sql.AsSql(Sql.Round(r.D35s2, r.P)))
				.ToArray();
			act
				.ShouldThrow<Exception>()
				.Message
				.ShouldContain("ROUND precision is out of range for Decimal(35,2)");

			// at exactly -(integer digits) the answer is not 0: 5·10^12 rounds to 10^13, which Decimal(22,9) cannot hold
			using var boundary = db.CreateLocalTable("RoundNegativeDynamicWideBoundary", new[]
			{
				new RoundNegativeDynamicWide { Id = 1, D22s9 = 5000000000000m, D35s2 = 0m, P = -13 },
			});

			Action atDigits = () => boundary
				.Select(r => Sql.AsSql(Sql.Round(r.D22s9, r.P)))
				.ToArray();
			atDigits
				.ShouldThrow<Exception>()
				.Message
				.ShouldContain("Value does not fit into decimal");

			// the constant path's twin: a literal precision does not take the runtime CASE
			Action atDigitsConstant = () => boundary
				.Select(r => Sql.AsSql(Sql.Round(r.D22s9, -13)))
				.ToArray();
			atDigitsConstant
				.ShouldThrow<Exception>()
				.Message
				.ShouldContain("Value does not fit into decimal");

			// below the boundary the same constant path answers 0, so the throw above is the overflow
			var belowDigitsConstant = t
				.Where(r => r.Id < 9)
				.Select(r => Sql.AsSql(Sql.Round(r.D22s9, -13)))
				.ToArray();

			belowDigitsConstant.ShouldAllBe(v => v == 0m);
		}

		sealed class RoundManyDigits
		{
			[PrimaryKey                        ] public int      Id { get; set; }
			[Column(Precision = 22, Scale =  9)] public decimal  D  { get; set; }
			[Column(Precision = 22, Scale =  9)] public decimal? N  { get; set; }
			[Column                            ] public int      P  { get; set; }
		}

		static decimal RoundTo(decimal value, int precision, MidpointRounding mp)
		{
			if (precision >= 0)
				return Math.Round(value, precision, mp);

			var factor = (decimal)Math.Pow(10, -precision);

			return Math.Round(value / factor, mp) * factor;
		}

		// A Double carries ~15-17 significant digits, so rounding must not pass a Decimal through one: these values
		// either scale past 2^53 or carry a residue (.4999999) that a Double turns into a tie.
		[Test]
#pragma warning disable NUnit4001
		public void Round24([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundManyDigits { Id =  1, D =    900719925474.09931m,     P =  4 },
				new RoundManyDigits { Id =  2, D =    123456789012.34567m,     P =  5 },
				new RoundManyDigits { Id =  3, D =     12345678901.234999999m, P =  2 },
				new RoundManyDigits { Id =  4, D =     12345678901.225m,       P =  2 },
				new RoundManyDigits { Id =  5, D =     12345678901.235m,       P =  2 },
				new RoundManyDigits { Id =  6, D =    -12345678901.225m,       P =  2 },
				new RoundManyDigits { Id =  7, D =    -12345678901.235m,       P =  2 },
				new RoundManyDigits { Id =  8, D = 1234567849999.999999999m,   P = -5 },
				new RoundManyDigits { Id =  9, D = 1234567949999.999999999m,   P = -5 },
				new RoundManyDigits { Id = 10, D = 1234567890123.499999999m,   P =  0 },
				new RoundManyDigits { Id = 11, D = 1234567890122.5m,           P =  0 },
				new RoundManyDigits { Id = 12, D = 0m,                         P =  2 },
			};

			foreach (var r in data)
				r.N = r.Id == 12 ? null : r.D;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var expected = new List<(string, int, decimal?)>();
			var actual   = new List<(string, int, decimal?)>();

			expected.AddRange(data
				.Where(r => r.P > 0)
				.OrderBy(r => r.Id)
				.Select(r => ("constant", r.Id, (decimal?)Math.Round(r.D, r.P, mp))));

			// literal precisions: a captured variable would be a parameter and take the runtime path
			var constant = t
				.Where(r => r.P > 0)
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					R4 = Sql.AsSql(Math.Round(r.D, 4, mp)),
					R5 = Sql.AsSql(Math.Round(r.D, 5, mp)),
					R2 = Sql.AsSql(Math.Round(r.D, 2, mp)),
					r.P,
				})
				.ToArray();

			actual.AddRange(constant.Select(r => ("constant", r.Id, (decimal?)(r.P == 4 ? r.R4 : r.P == 5 ? r.R5 : r.R2))));

			expected.AddRange(data
				.Where(r => r.P == 0)
				.OrderBy(r => r.Id)
				.Select(r => ("no precision", r.Id, (decimal?)Math.Round(r.D, mp))));

			actual.AddRange(t
				.Where(r => r.P == 0)
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, R = Sql.AsSql(Math.Round(r.D, mp)) })
				.AsEnumerable()
				.Select(r => ("no precision", r.Id, (decimal?)r.R)));

			expected.AddRange(data
				.Where(r => r.Id != 12)
				.OrderBy(r => r.Id)
				.Select(r => ("runtime", r.Id, (decimal?)RoundTo(r.D, r.P, mp))));

			var runtime = t
				.Where(r => r.Id != 12)
				.OrderBy(r => r.Id);

			var runtimeRounded = mp == MidpointRounding.AwayFromZero
				? runtime
					.Select(r => new { r.Id, R = Sql.AsSql(Sql.Round(r.D, r.P)) })
					.ToArray()
				: runtime
					.Select(r => new { r.Id, R = Sql.AsSql(Sql.RoundToEven(r.D, r.P)) })
					.ToArray();

			actual.AddRange(runtimeRounded.Select(r => ("runtime", r.Id, r.R)));

			expected.AddRange(data
				.Where(r => r.P == 2)
				.OrderBy(r => r.Id)
				.Select(r => ("nullable", r.Id, r.N == null ? null : (decimal?)Math.Round(r.N.Value, 2, mp))));

			var nullable = t
				.Where(r => r.P == 2)
				.OrderBy(r => r.Id);

			var nullableRounded = mp == MidpointRounding.AwayFromZero
				? nullable
					.Select(r => new { r.Id, R = Sql.AsSql(Sql.Round(r.N, 2)) })
					.ToArray()
				: nullable
					.Select(r => new { r.Id, R = Sql.AsSql(Sql.RoundToEven(r.N, 2)) })
					.ToArray();

			actual.AddRange(nullableRounded.Select(r => ("nullable", r.Id, r.R)));

			actual.ShouldBe(expected);
		}

		sealed class RoundScaffoldedDbType
		{
			[PrimaryKey                                                   ] public int     Id { get; set; }
			[Column(DbType = "Decimal(6, 2)", Precision = 6, Scale = 2)] public decimal D  { get; set; }
		}

		// The scaffolder emits DbType beside Precision/Scale: the computed CASTs must render their own type, not the DbType.
		[Test]
#pragma warning disable NUnit4001
		public void Round25([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundScaffoldedDbType { Id = 1, D =  1234.56m },
				new RoundScaffoldedDbType { Id = 2, D = -1234.55m },
				new RoundScaffoldedDbType { Id = 3, D =  1000.05m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var stored = t
				.OrderBy(r => r.Id)
				.Select(r => r.D)
				.ToArray();

			var expectedStored = data
				.Select(r => r.D)
				.ToArray();

			stored.ShouldBe(expectedStored, "round trip");

			var rounded = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Math.Round(r.D, 1, mp)));

			AssertQuery(rounded, ByValue);
		}

		// YQL refuses to cast a Decimal with no integer digits to scale 0: such a value rounds to 0 by comparison, and a
		// result of +-1, which the type cannot hold, fails the query.
		[Test]
#pragma warning disable NUnit4001
		public void Round26([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundDynamicNoIntegerDigits { Id = 1, D =  0.1234m, P = -1 },
				new RoundDynamicNoIntegerDigits { Id = 2, D = -0.4999m, P = -1 },
				new RoundDynamicNoIntegerDigits { Id = 3, D =  0.5000m, P = -1 },
				new RoundDynamicNoIntegerDigits { Id = 4, D = -0.5000m, P = -1 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			// away from zero, +-0.5 rounds to +-1, which Decimal(4,4) cannot hold
			var maxId = mp == MidpointRounding.ToEven ? 4 : 2;

			var expected = data
				.Where(r => r.Id <= maxId)
				.OrderBy(r => r.Id)
				.Select(r => (r.Id, Math.Round(r.D, mp), 0m))
				.ToArray();

			var source = t
				.Where(r => r.Id <= maxId)
				.OrderBy(r => r.Id);

			var rounded = source
				.Select(r => Sql.AsSql(Math.Round(r.D, mp)))
				.ToArray();

			var negative = mp == MidpointRounding.AwayFromZero
				? source
					.Select(r => Sql.AsSql(Sql.Round(r.D, -1)))
					.ToArray()
				: source
					.Select(r => Sql.AsSql(Sql.RoundToEven(r.D, -1)))
					.ToArray();

			rounded.Length.ShouldBe(expected.Length);
			negative.Length.ShouldBe(expected.Length);

			var actual = expected
				.Select((r, i) => (r.Id, rounded[i], negative[i]!.Value))
				.ToArray();

			actual.ShouldBe(expected);

			if (mp == MidpointRounding.AwayFromZero)
			{
				foreach (var id in new[] { 3, 4 })
				{
					Action act = () => t
						.Where(r => r.Id == id)
						.Select(r => Sql.AsSql(Math.Round(r.D, mp)))
						.ToArray();

					act
						.ShouldThrow<Exception>()
						.Message
						.ShouldContain("ROUND result is out of range for Decimal(4,4)");
				}
			}
		}

		sealed class RoundComputed
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column                           ] public int     G  { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal D  { get; set; }
		}

		// A computed Decimal (SUM, AVG, a product) need not carry the type linq2db infers for it, while the tie
		// arithmetic of away-from-zero demands identical Decimal types.
		[Test]
#pragma warning disable NUnit4001
		public void Round27([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundComputed { Id = 1, G = 1, D =  1.25m },
				new RoundComputed { Id = 2, G = 1, D =  1.25m },
				new RoundComputed { Id = 3, G = 2, D = -2.25m },
				new RoundComputed { Id = 4, G = 2, D = -0.25m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var groups =
				from r in t
				group r by r.G into g
				orderby g.Key
				select new
				{
					Sum     = Sql.AsSql(Math.Round(g.Sum(x => x.D), mp)),
					Average = Sql.AsSql(Math.Round(g.Average(x => x.D), mp)),
				};

			AssertQuery(groups);

			var products = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Math.Round(r.D * r.D, mp)));

			AssertQuery(products, ByValue);
		}

		// A precision past the integer digits rounds every value of the type to 0, which the widened type that would
		// carry the extra scale has no room left to compute.
		[Test]
		public void Round28([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new RoundManyDigits { Id = 1, D =              1.5m,             N =  1.5m },
				new RoundManyDigits { Id = 2, D =  1000000000000.5m,             N = null  },
				new RoundManyDigits { Id = 3, D =  9999999999999.999999999m,     N = -5000000000000m },
				new RoundManyDigits { Id = 4, D = -9999999999999.999999999m,     N =  999999999999.5m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			// literal precisions: a captured variable would be a parameter and take the runtime path
			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Away = Sql.AsSql(Sql.Round(r.D, -14)),
					Even = Sql.AsSql(Sql.RoundToEven(r.D, -20)),
					N    = Sql.AsSql(Sql.Round(r.N, -14)),
				})
				.ToArray();

			var expected = data
				.Select(r => new { r.Id, Away = (decimal?)0m, Even = (decimal?)0m, N = r.N == null ? null : (decimal?)0m })
				.ToArray();

			result.ShouldBe(expected);

			// a computed value can carry a type other than the one inferred for it (Decimal(22,9) for this product)
			using var wide = db.CreateLocalTable(new[]
			{
				new RoundNegativeDynamicWide { Id = 1, D22s9 = 1.5m, D35s2 = 1000m             },
				new RoundNegativeDynamicWide { Id = 2, D22s9 = 2.5m, D35s2 = 1000m             },
				new RoundNegativeDynamicWide { Id = 3, D22s9 = 0m,   D35s2 = 100000000000000m },
			});

			var computed = wide
				.Where(r => r.Id < 3)
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Sql.Round(r.D35s2 * r.D35s2, -14) + r.D22s9))
				.ToArray();

			computed.ShouldBe(new decimal?[] { 1.5m, 2.5m });

			// one that exceeds it fails rather than rounding to 0
			Action act = () => wide
				.Where(r => r.Id == 3)
				.Select(r => Sql.AsSql(Sql.Round(r.D35s2 * r.D35s2, -14)))
				.ToArray();
			act
				.ShouldThrow<Exception>()
				.Message
				.ShouldContain("ROUND value is out of range for Decimal(22,9)");
		}

		// Rounding a computed value must leave it in its inferred type, on every branch of a runtime precision's CASE and
		// on the constant path, or YQL rejects the IF and the addition.
		[ActiveIssue(6056, Configuration = TestProvName.AllYdb, SkipForNonLinqService = true,
			ErrorTypeName = "Grpc.Core.RpcException", ErrorMessage = "Failed to convert type: Decimal(35,13) to Decimal(22,13)",
			Details = "A Transform rebuild on the remote path gives the typed division its CLR type only, so the non-mandatory narrowing cast over it is folded")]
		[Test]
		public void Round29([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new RoundNegativeDynamicWide { Id = 1, D35s2 = 1000m, P = -14 },
				new RoundNegativeDynamicWide { Id = 2, D35s2 = 1000m, P =   2 },
				new RoundNegativeDynamicWide { Id = 3, D35s2 = 1000m, P =  -4 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Sql.Round(r.D35s2 * r.D35s2, r.P)))
				.ToArray();

			result.ShouldBe(new decimal?[] { 0m, 1000000m, 1000000m });

			// the constant path narrows the same way, and its result meets a column of the inferred type
			var constant = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Sql.Round(r.D35s2 * r.D35s2, 2) + r.D22s9))
				.ToArray();

			constant.ShouldBe(new decimal?[] { 1000000m, 1000000m, 1000000m });
		}

		sealed class RoundComputedScale
		{
			[PrimaryKey                        ] public int     Id  { get; set; }
			[Column                            ] public int     G   { get; set; }
			[Column(Precision = 20, Scale = 12)] public decimal H   { get; set; }
			[Column(Precision = 25, Scale = 12)] public decimal H13 { get; set; }
			[Column(Precision = 35, Scale = 20)] public decimal K   { get; set; }
			[Column(Precision = 35, Scale = 22)] public decimal W   { get; set; }
			[Column(Precision = 20, Scale = 13)] public decimal T   { get; set; }
			[Column                            ] public int     P   { get; set; }
			[Column                            ] public int     P2  { get; set; }
		}

		static readonly RoundComputedScale[] _roundComputedScale =
		{
			new() { Id = 1, G = 1, H = 1.749999999750m, H13 =  4000000000000.122499999998m, K =  0.06249999999999999998m, W =  1.7499999999999999999998m, T =  0.0624999999998m, P =  0, P2 = 2 },
			new() { Id = 2, G = 2, H = 1.249999999750m, H13 = -4000000000000.122499999998m, K =  0.06749999999999999998m, W =  1.2499999999999999999998m, T =  0.0674999999998m, P =  0, P2 = 2 },
			new() { Id = 3, G = 3, H = 0.062499999998m,                                     K = -0.06249999999999999998m, W = -1.7499999999999999999998m, T = -0.0624999999998m, P =  2, P2 = 2 },
			new() { Id = 4, G = 4, H = 0.067499999998m,                                                                                                                         P =  2, P2 = 2 },
			new() { Id = 5, G = 5, H = 7.499999999975m,                                                                                                                         P = -1, P2 = 2 },
			new() { Id = 6, G = 1, H = 1.749999999750m,                                                                                                                         P =  0, P2 = 2 },
		};

		// A computed Decimal is inferred Decimal(22,9), while YQL computes it in the operands' type (H + H is
		// Decimal(20,12)), so a work type of the inferred scale would round its extra digits first. K, W and T sit on
		// the work type's scale for their path, H13 on its integer digits.
		[Test]
#pragma warning disable NUnit4001
		public void Round30([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = _roundComputedScale;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var ordered = data
				.OrderBy(r => r.Id)
				.ToArray();

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					None = Sql.AsSql(Math.Round(r.H + r.H, mp)),
					Zero = Sql.AsSql(Math.Round(r.H + r.H, 0, mp)),
					Two  = Sql.AsSql(Math.Round(r.H + r.H, 2, mp)),
					H13  = Sql.AsSql(Math.Round(r.H13 + r.H13, 2, mp)),
					K    = Sql.AsSql(Math.Round(r.K + r.K, 2, mp)),
					W    = Sql.AsSql(Math.Round(r.W + r.W, mp)),
				})
				.ToArray();

			var expected = ordered
				.Select(r => new
				{
					None = Math.Round(r.H + r.H, mp),
					Zero = Math.Round(r.H + r.H, 0, mp),
					Two  = Math.Round(r.H + r.H, 2, mp),
					H13  = Math.Round(r.H13 + r.H13, 2, mp),
					K    = Math.Round(r.K + r.K, 2, mp),
					W    = Math.Round(r.W + r.W, mp),
				})
				.ToArray();

			result.ShouldBe(expected);

			// literal precisions: a captured variable would be a parameter and take the runtime path
			var negative = mp == MidpointRounding.AwayFromZero
				? t
					.OrderBy(r => r.Id)
					.Select(r => Sql.AsSql(Sql.Round(r.H + r.H, -1)))
					.ToArray()
				: t
					.OrderBy(r => r.Id)
					.Select(r => Sql.AsSql(Sql.RoundToEven(r.H + r.H, -1)))
					.ToArray();

			var expectedNegative = ordered
				.Select(r => (decimal?)RoundTo(r.H + r.H, -1, mp))
				.ToArray();

			negative.ShouldBe(expectedNegative);

			var sums =
				(
					from r in t
					group r by r.G into g
					orderby g.Key
					select Sql.AsSql(Math.Round(g.Sum(x => x.H), mp))
				)
				.ToArray();

			var expectedSums = data
				.GroupBy(r => r.G)
				.OrderBy(g => g.Key)
				.Select(g => Math.Round(g.Sum(x => x.H), mp))
				.ToArray();

			sums.ShouldBe(expectedSums);
		}

		[ActiveIssue(6056, Configuration = TestProvName.AllYdb, SkipForNonLinqService = true,
			ErrorTypeName = "Grpc.Core.RpcException", ErrorMessage = "Failed to convert type: Decimal(35,13) to Decimal(22,13)",
			Details = "A Transform rebuild on the remote path gives the typed division its CLR type only, so the non-mandatory narrowing cast over it is folded")]
		[Test]
#pragma warning disable NUnit4001
		public void Round31([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = _roundComputedScale;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var ordered = data
				.OrderBy(r => r.Id)
				.ToArray();

			var result = mp == MidpointRounding.AwayFromZero
				? t
					.OrderBy(r => r.Id)
					.Select(r => new
					{
						H   = Sql.AsSql(Sql.Round(r.H + r.H, r.P)),
						H13 = Sql.AsSql(Sql.Round(r.H13 + r.H13, r.P2)),
						T   = Sql.AsSql(Sql.Round(r.T + r.T, r.P2)),
					})
					.ToArray()
				: t
					.OrderBy(r => r.Id)
					.Select(r => new
					{
						H   = Sql.AsSql(Sql.RoundToEven(r.H + r.H, r.P)),
						H13 = Sql.AsSql(Sql.RoundToEven(r.H13 + r.H13, r.P2)),
						T   = Sql.AsSql(Sql.RoundToEven(r.T + r.T, r.P2)),
					})
					.ToArray();

			var expected = ordered
				.Select(r => new
				{
					H   = (decimal?)RoundTo(r.H + r.H, r.P, mp),
					H13 = (decimal?)RoundTo(r.H13 + r.H13, r.P2, mp),
					T   = (decimal?)RoundTo(r.T + r.T, r.P2, mp),
				})
				.ToArray();

			result.ShouldBe(expected);
		}

		sealed class RoundDoubleStored
		{
			[PrimaryKey                        ] public int     Id { get; set; }
			[Column(DataType = DataType.Double)] public decimal D  { get; set; }
			[Column                            ] public int     P  { get; set; }
		}

		// A decimal stored as Double is not a YQL Decimal: it rounds in Double, not through Decimal casts.
		[Test]
#pragma warning disable NUnit4001
		public void Round32([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundDoubleStored { Id = 1, D =  2.5m,  P = 1 },
				new RoundDoubleStored { Id = 2, D =  3.75m, P = 1 },
				new RoundDoubleStored { Id = 3, D = -2.5m,  P = 1 },
				new RoundDoubleStored { Id = 4, D =  1.25m, P = 1 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = mp == MidpointRounding.AwayFromZero
				? t
					.OrderBy(r => r.Id)
					.Select(r => new
					{
						None    = Sql.AsSql(Math.Round(r.D, mp)),
						One     = Sql.AsSql(Math.Round(r.D, 1, mp)),
						Runtime = Sql.AsSql(Sql.Round(r.D, r.P)),
					})
				: t
					.OrderBy(r => r.Id)
					.Select(r => new
					{
						None    = Sql.AsSql(Math.Round(r.D, mp)),
						One     = Sql.AsSql(Math.Round(r.D, 1, mp)),
						Runtime = Sql.AsSql(Sql.RoundToEven(r.D, r.P)),
					});

			AssertQueryWithinDelta(query);
		}

		sealed class RoundDeclaredShapeFull
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column(Precision = 30, Scale = 9)] public decimal D  { get; set; }
			[Column(Precision = 22, Scale = 2)] public decimal S  { get; set; }
			[Column                           ] public decimal B  { get; set; }
			[Column                           ] public int     P  { get; set; }
		}

		sealed class RoundDeclaredShape
		{
			[PrimaryKey            ] public int     Id { get; set; }
			[Column(Precision = 30)] public decimal D  { get; set; }
			[Column(Scale = 2)     ] public decimal S  { get; set; }
			[Column                ] public decimal B  { get; set; }
			[Column                ] public int     P  { get; set; }
		}

		// A column declaring only one of Precision and Scale keeps its declared sizing, while a column declaring neither
		// is sized as a computed value is: all must round every digit they hold. The table is written through a fully
		// declared mapping, as a Precision-only one cannot be written over LinqService.
		[Test]
#pragma warning disable NUnit4001
		public void Round33([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundDeclaredShapeFull { Id = 1, D =  123456789012345678.125m, S =  1234567890123456.25m, B =  9999999999999.125m, P = 2 },
				new RoundDeclaredShapeFull { Id = 2, D = -123456789012345678.135m, S = -1234567890123456.35m, B = -9999999999999.135m, P = 2 },
				new RoundDeclaredShapeFull { Id = 3, D =  123456789012345678.5m,   S =  1234567890123456.15m, B =  9999999999998.5m,   P = 2 },
			};

			using var db   = GetDataContext(context);
			using var full = db.CreateLocalTable(data);

			var t = db
				.GetTable<RoundDeclaredShape>()
				.TableName(full.TableName);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					D    = Sql.AsSql(Math.Round(r.D, mp)),
					DTwo = Sql.AsSql(Math.Round(r.D, 2, mp)),
					SOne = Sql.AsSql(Math.Round(r.S, 1, mp)),
					B    = Sql.AsSql(Math.Round(r.B, mp)),
				});

			AssertQuery(query);
		}

		[ActiveIssue(6056, Configuration = TestProvName.AllYdb, SkipForNonLinqService = true,
			ErrorTypeName = "Grpc.Core.RpcException", ErrorMessage = "Failed to convert type: Decimal(35,13) to Decimal(22,13)",
			Details = "A Transform rebuild on the remote path gives the typed division its CLR type only, so the non-mandatory narrowing cast over it is folded")]
		[Test]
#pragma warning disable NUnit4001
		public void Round34([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundDeclaredShapeFull { Id = 1, B =  9999999999999.125m, P = 2 },
				new RoundDeclaredShapeFull { Id = 2, B = -9999999999999.135m, P = 2 },
				new RoundDeclaredShapeFull { Id = 3, B =  9999999999998.5m,   P = 0 },
			};

			using var db   = GetDataContext(context);
			using var full = db.CreateLocalTable(data);

			var t = db
				.GetTable<RoundDeclaredShape>()
				.TableName(full.TableName);

			var query = mp == MidpointRounding.AwayFromZero
				? t
					.OrderBy(r => r.Id)
					.Select(r => Sql.AsSql(Sql.Round(r.B, r.P)))
				: t
					.OrderBy(r => r.Id)
					.Select(r => Sql.AsSql(Sql.RoundToEven(r.B, r.P)));

			AssertQuery(query, ByNullableValue);
		}

		[Test]
#pragma warning disable NUnit4001
		public void Round35([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundDeclaredShapeFull { Id = 1, B =  9999999999999.125m },
				new RoundDeclaredShapeFull { Id = 2, B = -9999999999999.135m },
				new RoundDeclaredShapeFull { Id = 3, B =  9999999999998.5m   },
			};

			using var db   = GetDataContext(context);
			using var full = db.CreateLocalTable(data);

			var t = db
				.GetTable<RoundDeclaredShape>()
				.TableName(full.TableName);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Math.Round(r.B, 2, mp)));

			AssertQuery(query, ByValue);
		}

		sealed class DecimalStoredDouble
		{
			[PrimaryKey                                                    ] public int    Id { get; set; }
			[Column(DataType = DataType.Decimal)                           ] public double A  { get; set; }
			[Column(DataType = DataType.Decimal)                           ] public double B  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 2)] public double C  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 22, Scale = 9)] public double L  { get; set; }
			[Column                                                        ] public double F  { get; set; }
		}

		// A double stored as Decimal computes in Double, as the C# expression does: beside a floating operand (APlusF) its
		// Decimal side is cast; beside another Decimal operand, a column or a literal typed by one, both sides are.
		[Test]
		public void DecimalStoredDoubleArithmetic([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var data = new[]
			{
				new DecimalStoredDouble { Id = 1, A =  1,    B = 3, C = 1.25, L = 12345678.5, F = 0.5  },
				new DecimalStoredDouble { Id = 2, A = -2.25, B = 7, C = 2.5,  L = -3.25,      F = 1.25 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					APlusC   = Sql.AsSql(r.A + r.C),
					CDivB    = Sql.AsSql(r.C / r.B),
					ADiv3    = Sql.AsSql(r.A / 3.0),
					CTimesC  = Sql.AsSql(r.C * r.C),
					LTimesL  = Sql.AsSql(r.L * r.L),
					ATimes25 = Sql.AsSql(r.A * 2.5),
					APlusF   = Sql.AsSql(r.A + r.F),
					ARounded = Sql.AsSql(Math.Round(r.A, 1)),
				});

			AssertQuery(query);
		}

		sealed class RoundDecimalStoredDouble
		{
			[PrimaryKey                                                    ] public int    Id { get; set; }
			[Column(DataType = DataType.Decimal)                           ] public double A  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 2)] public double C  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 22, Scale = 9)] public double L  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 5,  Scale = 3)] public double N  { get; set; }
			[Column                                                        ] public double F  { get; set; }
		}

		// A double stored as Decimal rounds in Double: neither 10^p nor the scaled value need fit the column, and the
		// result stays a Double beside a floating column or in arithmetic with another Decimal-stored double. With no
		// precision the result keeps the column's type, so it still compares with the column. A runtime precision
		// truncates a fractional value first (row 5).
		[Test]
#pragma warning disable NUnit4001
		public void Round38([IncludeDataSources(true, TestProvName.AllYdb)] string context, [Values(MidpointRounding.ToEven, MidpointRounding.AwayFromZero)] MidpointRounding mp)
#pragma warning restore NUnit4001
		{
			var data = new[]
			{
				new RoundDecimalStoredDouble { Id = 1, A =  1000000000000.25, C =  99999999.25, L =  10000000000.0625, N =  1.125,  F = 1 },
				new RoundDecimalStoredDouble { Id = 2, A = -1000000000000.25, C = -99999999.25, L = -10000000000.0625, N = -1.125,  F = 1 },
				new RoundDecimalStoredDouble { Id = 3, A =  2.5,              C =  2.5,          L =  2.5,              N =  2.5,    F = 1 },
				new RoundDecimalStoredDouble { Id = 4, A =  3,                C =  3,            L =  3,                N =  3,      F = 1 },
				new RoundDecimalStoredDouble { Id = 5, A =  2.25,             C =  2.25,         L =  2.25,             N =  2.25,   F = 1.25 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					A           = Sql.AsSql(Math.Round(r.A, 1, mp)),
					C           = Sql.AsSql(Math.Round(r.C, 1, mp)),
					L           = Sql.AsSql(Math.Round(r.L, 3, mp)),
					N           = Sql.AsSql(Math.Round(r.N, 2, mp)),
					RuntimeAway = Sql.AsSql(Sql.Round(r.A, (int)r.F)),
					RuntimeEven = Sql.AsSql(Sql.RoundToEven(r.A, (int)r.F)),
					None        = Sql.AsSql(Math.Round(r.A * 10, mp)),
					NoneSame    = Sql.AsSql(Math.Round(r.C, mp) == r.C),
					GreaterF    = Sql.AsSql(Math.Round(r.A, 1, mp) > r.F),
					PlusL       = Sql.AsSql(Math.Round(r.C, 1, mp) + r.L),
				});

			AssertQuery(query);
		}

		sealed class WholePartDecimal
		{
			[PrimaryKey                                                    ] public int     Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 22, Scale = 9)] public decimal D  { get; set; }
		}

		// A Decimal(22,9) value must not pass through Double: 1234567890123.999999999 has 22 significant digits.
		[ActiveIssue(6041, Configuration = TestProvName.AllYdb, ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage = "should be{0}{ Floor = 1234567890123, Ceiling = 1234567890124, Truncate = 1234567890123 }{1}but was",
			Details = "Floor, Ceiling and Truncate go through Double and land one unit off; measured on YDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6041")]
		// YDB: Math::Floor/Ceil/Trunc are Double-only UDFs, so a Decimal(22,9) loses digits; DuckDB is the control
		public void FloorCeilingTruncateKeepDecimalPrecision([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllDuckDB)] string context)
		{
			var data = new[]
			{
				new WholePartDecimal { Id = 1, D =  1234567890123.999999999m },
				new WholePartDecimal { Id = 2, D =  1234567890123.000000001m },
				new WholePartDecimal { Id = 3, D = -1234567890123.999999999m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Floor    = Sql.AsSql(Math.Floor(r.D)),
					Ceiling  = Sql.AsSql(Math.Ceiling(r.D)),
					Truncate = Sql.AsSql(Math.Truncate(r.D)),
				})
				.ToArray();

			var expected = data
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Floor    = Math.Floor(r.D),
					Ceiling  = Math.Ceiling(r.D),
					Truncate = Math.Truncate(r.D),
				})
				.ToArray();

			result.ShouldBe(expected);
		}

		sealed class RoundDoubleValue
		{
			[PrimaryKey] public int    Id { get; set; }
			[Column    ] public double V  { get; set; }
		}

		// FLOOR(v + 0.5) is not away-from-zero rounding: the addition itself rounds, so 0.49999999999999994 + 0.5 is 1
		// and 4503599627370497 + 0.5 is 4503599627370498.
		[ActiveIssue(6266, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage = "should be{0}[0d, 0d, 4503599627370497d]{1}but was",
			Details = "The FLOOR(v + 0.5) emulation rounds in the addition: 0.49999999999999994 gives 1 and 2^52 + 1 gives 2^52 + 2; measured on PostgreSQL 18")]
		[ActiveIssue(6663, Configuration = TestProvName.AllSQLiteBase, ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage = "should be{0}[0d, 0d, 4503599627370497d]{1}but was",
			Details = "SQLite's own ROUND adds 0.5 too, so 0.49999999999999994 gives 1 and -0.49999999999999994 gives -1; measured on SQLite.Classic and SQLite.MS")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6266")]
		// PostgreSQL emulates it as FLOOR(v + 0.5) and SQLite's ROUND adds 0.5 too; both round in the addition, so both are affected and gated
		public void RoundAwayFromZeroDoubleNearMidpointAndAbove2Pow52([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new[]
			{
				new RoundDoubleValue { Id = 1, V =  0.49999999999999994 },
				new RoundDoubleValue { Id = 2, V = -0.49999999999999994 },
				new RoundDoubleValue { Id = 3, V =  4503599627370497    },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Mode   = Sql.AsSql(Math.Round(r.V, MidpointRounding.AwayFromZero)),
					Digits = Sql.AsSql(Math.Round(r.V, 0, MidpointRounding.AwayFromZero)),
					Plain  = Sql.AsSql(Sql.Round(r.V)),
				})
				.ToArray();

			var expected = new[] { 0d, 0d, 4503599627370497d };

			var expectedPlain = expected
				.Select(v => (double?)v)
				.ToArray();

			result
				.Select(r => r.Mode)
				.ShouldBe(expected);
			result
				.Select(r => r.Digits)
				.ShouldBe(expected);
			result
				.Select(r => r.Plain)
				.ShouldBe(expectedPlain);
		}

		// A value just below a midpoint must round down, whatever the engine's ROUND does with it.
		[ActiveIssue(6273, Configuration = TestProvName.AllFirebird, ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage = "should be{0}[1d, 0d, -1d]{1}but was",
			Details = "Firebird's ROUND(v, 0) rounds values just below a midpoint away from zero; measured on Firebird 5")]
		[ActiveIssue(6663, Configuration = TestProvName.AllSQLiteBase, ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage = "should be{0}[1d, 0d, -1d]{1}but was",
			Details = "SQLite's ROUND adds 0.5, so 0.49999999999999994 gives 1; measured on SQLite.Classic and SQLite.MS")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6273")]
		// Firebird's ROUND rounds a value just below a midpoint up and SQLite's ROUND adds 0.5 too; both are affected and gated, no healthy control
		public void RoundDoubleJustBelowMidpoint([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new[]
			{
				new RoundDoubleValue { Id = 1, V =  1.4999999999999998 },
				new RoundDoubleValue { Id = 2, V =  0.49999999999999994 },
				new RoundDoubleValue { Id = 3, V = -1.4999999999999998 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Even = Sql.AsSql(Math.Round(r.V)),
					Away = Sql.AsSql(Math.Round(r.V, MidpointRounding.AwayFromZero)),
				})
				.ToArray();

			var expected = new[] { 1d, 0d, -1d };

			result
				.Select(r => r.Even)
				.ShouldBe(expected);
			result
				.Select(r => r.Away)
				.ShouldBe(expected);
		}

		sealed class RoundLargeDecimal
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal S2 { get; set; }
			[Column(Precision = 18, Scale = 1)] public decimal S1 { get; set; }
		}

		// Rounding to even with a precision must not multiply a large decimal past its type: 9876543210987654.33 * 2 overflows
		// Decimal(18), and 49999999999999999.5 must keep its last digit.
		[ActiveIssue(6275, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException",
			ErrorMessage = "Overflow in multiplication of DECIMAL(18)",
			Details = "The value * 2 round-to-even emulation overflows Decimal(18); measured on DuckDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6275")]
		// DuckDB: the round-to-even emulation multiplies value * 2 and overflows Decimal(18); PostgreSQL 18 is the control, SQLite cannot hold 18 digits
		public void RoundToEvenLargeDecimalWithPrecision([IncludeDataSources(true, TestProvName.AllDuckDB, ProviderName.PostgreSQL18)] string context)
		{
			var data = new[]
			{
				new RoundLargeDecimal { Id = 1, S2 = 9876543210987654.33m, S1 = 50000000000000000.5m },
				new RoundLargeDecimal { Id = 2, S2 = 9876543210987654.25m, S1 = 49999999999999999.5m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Mode     = Sql.AsSql(Math.Round(r.S2, 1)),
					Even     = Sql.AsSql(Sql.RoundToEven(r.S2, 1)),
					KeptMode = Sql.AsSql(Math.Round(r.S1, 1)),
					KeptEven = Sql.AsSql(Sql.RoundToEven(r.S1, 1)),
				})
				.ToArray();

			var expected = new[]
			{
				new { Mode = 9876543210987654.3m, Even = (decimal?)9876543210987654.3m, KeptMode = 50000000000000000.5m, KeptEven = (decimal?)50000000000000000.5m },
				new { Mode = 9876543210987654.2m, Even = (decimal?)9876543210987654.2m, KeptMode = 49999999999999999.5m, KeptEven = (decimal?)49999999999999999.5m },
			};

			result.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6361")]
		// Access: Int() floors, so Int(x - 0.5) would take a negative value one unit low; SQLite is no control, its REAL storage returns Round(-2.4, 2) inexactly
		public void RoundAwayFromZeroNegativeValues([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			var data = new[]
			{
				new RoundNegative { Id = 1, D =   -9m   },
				new RoundNegative { Id = 2, D =   -2.4m },
				new RoundNegative { Id = 3, D =   -2.5m },
				new RoundNegative { Id = 4, D =   -2.6m },
				new RoundNegative { Id = 5, D = -100m   },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Whole  = Sql.AsSql(Math.Round(r.D, MidpointRounding.AwayFromZero)),
					Digits = Sql.AsSql(Math.Round(r.D, 2, MidpointRounding.AwayFromZero)),
				})
				.ToArray();

			result
				.Select(r => r.Whole)
				.ShouldBe(new[] { -9m, -2m, -3m, -3m, -100m });

			// Jet and ACE return Digits through a Double, which .NET 11 converts to decimal exactly
			AreEqualWithinDelta(new[] { -9m, -2.4m, -2.5m, -2.6m, -100m }, result.Select(r => r.Digits));
		}

		sealed class RoundWholeAmount
		{
			[PrimaryKey                       ] public int     Id     { get; set; }
			[Column(Precision = 10, Scale = 3)] public decimal Amount { get; set; }
			[Column                           ] public double  Mass   { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6362")]
		// Round(v, 0) is a whole number: 99.996 becomes 100, so it is not below 100. The issue is Access-only; SQLite is the control
		public void SqlRoundWithZeroPrecisionRoundsToWholeNumber([IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new[]
			{
				new RoundWholeAmount { Id = 1, Amount = 99.996m, Mass = 99.996 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var below = t
				.Where(r => Sql.Round(r.Amount, 0) < 100)
				.Select(r => r.Id)
				.ToArray();

			below.ShouldBeEmpty();

			var belowDouble = t
				.Where(r => Sql.Round(r.Mass, 0) < 100)
				.Select(r => r.Id)
				.ToArray();

			belowDouble.ShouldBeEmpty();

			var rounded = t
				.Select(r => Sql.AsSql(Sql.Round(r.Amount, 0)))
				.Single();

			rounded.ShouldBe(100m);

			var roundedDouble = t
				.Select(r => Sql.AsSql(Sql.Round(r.Mass, 0)))
				.Single();

			roundedDouble.ShouldBe(100d);
		}

		sealed class DecimalBalance
		{
			[PrimaryKey                                                   ] public int     Id      { get; set; }
			// ClickHouse has no type name for DataType.Decimal; it picks its decimal type from the precision
			[Column(Precision = 18, Scale = 2, Configuration = ProviderName.ClickHouse)]
			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)] public decimal Balance { get; set; }
		}

		// A decimal value compared with a stored column keeps its own scale: 10.00 is below 10.009, so only 10.01 matches.
		[ActiveIssue(6369, Configuration = TestProvName.AllYdb, ErrorTypeName = "System.OverflowException",
			ErrorMessage = "does not fit Decimal(18, 2)",
			Details = "The value is typed by the column's Decimal(18,2) and the bound parameter overflows; measured on YDB")]
		[ActiveIssue(6369, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2]{1}but was",
			Details = "the decimal literal is cast to the column's scale, so a row it should exclude matches; measured on ClickHouse.Driver and ClickHouse.Octonica")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6369")]
		// ClickHouse and YDB: a decimal beside a stored column takes the column's scale (cut on ClickHouse, overflow on YDB); SQLite is the control
		public void DecimalLiteralBesideStoredColumnKeepsScale([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new[]
			{
				new DecimalBalance { Id = 1, Balance = 10.00m },
				new DecimalBalance { Id = 2, Balance = 10.01m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var amount = 10.009m;

			var ids = t
				.Where(a => a.Balance >= amount)
				.OrderBy(a => a.Id)
				.Select(a => a.Id)
				.ToArray();

			ids.ShouldBe(new[] { 2 });
		}

		[ActiveIssue(6369, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2]{1}but was", Details = "The literal is cut to the column's scale; measured on ClickHouse.Driver. YDB passes")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6369")]
		// ClickHouse cuts an inlined decimal literal to the scale of the stored column beside it; the issue also names YDB, which passes; SQLite is the control
		public void DecimalInlinedLiteralBesideStoredColumnKeepsScale([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new[]
			{
				new DecimalBalance { Id = 1, Balance = 10.00m },
				new DecimalBalance { Id = 2, Balance = 10.01m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			db.InlineParameters = true;

			var amount = 10.009m;

			var ids = t
				.Where(a => a.Balance >= amount)
				.OrderBy(a => a.Id)
				.Select(a => a.Id)
				.ToArray();

			ids.ShouldBe(new[] { 2 });
		}

		// ClickHouse rounds a Float at a midpoint to even, so 2.5 must not stay 2 under AwayFromZero.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6373")]
		// ClickHouse: ROUND on Float32/Float64 uses banker's rounding at a midpoint, unlike Decimal; SQLite is the control
		public void RoundDoubleAwayFromZeroMidpoints([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new[]
			{
				new RoundDoubleValue { Id = 1, V =  0.5 },
				new RoundDoubleValue { Id = 2, V =  1.5 },
				new RoundDoubleValue { Id = 3, V =  2.5 },
				new RoundDoubleValue { Id = 4, V = -2.5 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Mode  = Sql.AsSql(Math.Round(r.V, MidpointRounding.AwayFromZero)),
					Plain = Sql.AsSql(Sql.Round(r.V)),
				})
				.ToArray();

			result
				.Select(r => r.Mode)
				.ShouldBe(new[] { 1d, 2d, 3d, -3d });
			result
				.Select(r => r.Plain)
				.ShouldBe(new double?[] { 1, 2, 3, -3 });

			var below = t
				.Where(r => Math.Round(r.V, MidpointRounding.AwayFromZero) < 3)
				.OrderBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray();

			below.ShouldBe(new[] { 1, 2, 4 });
		}

		sealed class RoundMidpointValue
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column                           ] public double  D  { get; set; }
			[Column(Precision = 10, Scale = 1)] public decimal M  { get; set; }
		}

		// Round to even: -2.5 is -2, not -3, and -0.5 is 0.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6398")]
		public void RoundToEvenNegativeMidpoints([DataSources(true)] string context)
		{
			var data = new[]
			{
				new RoundMidpointValue { Id = 1, D = -4.5, M = -4.5m },
				new RoundMidpointValue { Id = 2, D = -2.5, M = -2.5m },
				new RoundMidpointValue { Id = 3, D = -1.5, M = -1.5m },
				new RoundMidpointValue { Id = 4, D = -0.5, M = -0.5m },
				new RoundMidpointValue { Id = 5, D =  0.5, M =  0.5m },
				new RoundMidpointValue { Id = 6, D =  1.5, M =  1.5m },
				new RoundMidpointValue { Id = 7, D =  2.5, M =  2.5m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Double      = Sql.AsSql(Math.Round(r.D)),
					DoubleMode  = Sql.AsSql(Math.Round(r.D, MidpointRounding.ToEven)),
					DoubleSql   = Sql.AsSql(Sql.RoundToEven(r.D)),
					Decimal     = Sql.AsSql(Math.Round(r.M)),
					DecimalMode = Sql.AsSql(Math.Round(r.M, MidpointRounding.ToEven)),
					DecimalSql  = Sql.AsSql(Sql.RoundToEven(r.M)),
				})
				.ToArray();

			var expected = data
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Double      = Math.Round(r.D),
					DoubleMode  = Math.Round(r.D, MidpointRounding.ToEven),
					DoubleSql   = (double?)Math.Round(r.D, MidpointRounding.ToEven),
					Decimal     = Math.Round(r.M),
					DecimalMode = Math.Round(r.M, MidpointRounding.ToEven),
					DecimalSql  = (decimal?)Math.Round(r.M, MidpointRounding.ToEven),
				})
				.ToArray();

			result.ShouldBe(expected);
		}

		sealed class PowScale
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column(Precision = 18, Scale = 4)] public decimal D  { get; set; }
		}

		// Sybase: https://stackoverflow.com/questions/25281843
		// The exponent must not take the type of a column the call is combined with: Decimal(18,4) cuts 0.00005 to 0.
		[Test]
		public void PowDecimalExponentScale([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new PowScale { Id = 1, D = 16m } });

			// 16^0.00005 + 16 = 17.000138..., 17.0001 where the result keeps the column's scale; a cut exponent gives 17
			var result = t
				.Select(r => Sql.AsSql(Sql.Power(r.D, 0.00005m) + r.D))
				.Single();

			result!.Value.ShouldBeInRange(17.00009m, 17.00015m);
		}

		sealed class PowBaseScale
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column(Precision = 18, Scale = 4)] public decimal D  { get; set; }
			[Column(Precision = 18, Scale = 4)] public decimal E  { get; set; }
		}

		// Sybase: https://stackoverflow.com/questions/25281843
		// The base must not take the scale of a column the call is combined with: Decimal(18,4) cuts 1.00005.
		[Test]
		public void PowDecimalBaseScale([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new PowBaseScale { Id = 1, D = 16m, E = 2m } });

			// 1.00005^2 + 16 = 17.0001000025, 17.0001 where the result keeps the column's scale; a cut base gives 17.0000 or 17.0002
			var result = t
				.Select(r => Sql.AsSql(Sql.Power(1.00005m, r.E) + r.D))
				.Single();

			result!.Value.ShouldBeInRange(17.00009m, 17.00011m);
		}

		sealed class RoundValueScale
		{
			[PrimaryKey                        ] public int     Id { get; set; }
			[Column(Precision = 18, Scale = 4) ] public decimal D  { get; set; }
			[Column(Precision = 18, Scale = 4) ] public decimal E  { get; set; }
			[Column                            ] public int     P  { get; set; }
			[Column                            ] public int     P3 { get; set; }
		}

		sealed class RoundValueScaleWide
		{
			[PrimaryKey                        ] public int     Id { get; set; }
			[Column(Precision = 35, Scale = 30)] public decimal W  { get; set; }
			[Column                            ] public int     P  { get; set; }
		}

		// A literal value or base keeps its own scale beside a column on YDB and ClickHouse, the providers whose literals render a
		// scale. ClickHouse's Power keeps the exact result, so the Pow cells are ranged.
		[Test]
		public void Round36([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new RoundValueScale { Id = 1, D = 16m, E = 2m, P = 4, P3 = 3 } });

			var result = t
				.Select(r => new
				{
					Pow      = Sql.AsSql(Sql.Power(1.00005m, r.E) + r.D),
					PowTiny  = Sql.AsSql(Sql.Power(0.00005m, r.E) + r.D),
					Away     = Sql.AsSql(Sql.Round(1.00005m, r.P) + r.D),
					Even     = Sql.AsSql(Sql.RoundToEven(1.00051m, r.P3) + r.D),
					AwayTiny = Sql.AsSql(Sql.Round(0.00005m, r.P) + r.D),
				})
				.Single();

			// 1.00005^2 + 16 = 17.0001000025 and 0.00005^2 + 16 = 16.0000000025; a cut base gives 17.0000 and 16. YDB keeps the
			// column's scale, so there PowTiny reads 16 either way and only proves the query runs.
			result.Pow!.Value.ShouldBeInRange(17.00009m, 17.00011m);

			if (context.IsAnyOf(TestProvName.AllClickHouse))
				result.PowTiny!.Value.ShouldBeInRange(16.000000002m, 16.000000003m);
			else
				result.PowTiny.ShouldBe(16m);

			result.Away.ShouldBe(17.0001m);
			result.Even.ShouldBe(17.001m);
			result.AwayTiny.ShouldBe(16.0001m);
		}

		// A scale of 28 or more cannot cut a decimal literal; such a value cannot be read back or written remotely either.
		[Test]
		public void Round37([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new RoundValueScaleWide { Id = 1, W = 16m, P = 4 } });

			var result = t
				.Select(r => Sql.AsSql(Sql.Round(1.00005m, r.P) + r.W == 17.0001m))
				.Single();

			result.ShouldBeTrue();
		}

		// Only YDB and ClickHouse render a decimal literal's scale, so only they can cut the value. A constant rounding scale
		// would be evaluated on the client unless wrapped.
		[Test]
		public void RoundDecimalValueScale([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new RoundValueScale { Id = 1, D = 16m, E = 2m, P = 4, P3 = 3 } });

			var result = t
				.Select(r => new
				{
					Away = Sql.AsSql(Sql.Round(1.00005m, Sql.AsSql(4)) + r.D),
					Even = Sql.AsSql(Sql.RoundToEven(1.00051m, Sql.AsSql(3)) + r.D),
				})
				.Single();

			result.Away.ShouldBe(17.0001m);
			result.Even.ShouldBe(17.001m);
		}

		sealed class RoundValueNarrowFamily
		{
			[PrimaryKey                                                       ] public int     Id  { get; set; }
			[Column(DataType = DataType.Decimal32, Precision = 9,  Scale = 2)] public decimal D32 { get; set; }
			[Column(DataType = DataType.Decimal64, Precision = 18, Scale = 2)] public decimal D64 { get; set; }
		}

		// A literal value keeps its own scale beside a narrow ClickHouse Decimal column: it takes Decimal128, so neither its
		// digits nor the column's integer digits are cut.
		[Test]
		public void RoundDecimalValueNarrowFamily([IncludeDataSources(true, TestProvName.AllClickHouse)] string context)
		{
			var data = new[]
			{
				new RoundValueNarrowFamily { Id = 1, D32 = 0m,       D64 = 0m                },
				new RoundValueNarrowFamily { Id = 2, D32 = 5000000m, D64 = 9000000000000000m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Away32  = Sql.AsSql(Sql.Round(1234567.125m, Sql.AsSql(1)) + r.D32),
					Even32  = Sql.AsSql(Sql.RoundToEven(1234567.125m, Sql.AsSql(2)) + r.D32),
					Scale32 = Sql.AsSql(Sql.Round(1.0000000005m, Sql.AsSql(9)) + r.D32),
					Small32 = Sql.AsSql(Sql.Round(1.125m, Sql.AsSql(1)) + r.D32),
					Away64  = Sql.AsSql(Sql.Round(1234567890123456.125m, Sql.AsSql(1)) + r.D64),
					Small64 = Sql.AsSql(Sql.Round(1.125m, Sql.AsSql(1)) + r.D64),
				});

			AssertQuery(query);

			var wide = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Wide32 = Sql.AsSql(Sql.Round(123456789.5m, Sql.AsSql(0)) + r.D32),
					Edge32 = Sql.AsSql(Sql.Round(12345678.5m, Sql.AsSql(0)) + r.D32),
					Wide64 = Sql.AsSql(Sql.Round(12345678901234567.5m, Sql.AsSql(0)) + r.D64),
				});

			AssertQuery(wide);
		}

		[Test]
		public void Sign([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Sign(p.MoneyValue) where t != 0 select t,
				from t in from p in db.Types select Math.Sign(p.MoneyValue) where t != 0 select t);
		}

		[Test]
		public void Sin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Sin((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Sin((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Sinh([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Sinh((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Sinh((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Sqrt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Sqrt((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Sqrt((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Tan([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Tan((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Tan((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Tanh([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Floor(Math.Tanh((double)p.MoneyValue / 15) * 15) where t != 0.1 select t,
				from t in from p in db.Types select Math.Floor(Math.Tanh((double)p.MoneyValue / 15) * 15) where t != 0.1 select t);
		}

		[Test]
		public void Truncate1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Truncate(p.MoneyValue) where t != 0.1m select t,
				from t in from p in db.Types select Math.Truncate(p.MoneyValue) where t != 0.1m select t);
		}

		[Test]
		public void Truncate2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in from p in Types select Math.Truncate((double)-p.MoneyValue) where t != 0.1 select t,
				from t in from p in db.Types select Math.Truncate((double)-p.MoneyValue) where t != 0.1 select t);
		}

		sealed class RoundValues
		{
			[PrimaryKey] public int      Id { get; set; }
			[Column    ] public decimal? D  { get; set; }
			[Column    ] public double?  F  { get; set; }
			[Column    ] public int?     P  { get; set; }
		}

		// Binary-exact midpoints only, so a double and a decimal round-trip must agree with the client body on every
		// provider. The null precision is a column cell: a literal null is folded to no precision before translation.
		static readonly RoundValues[] RoundValuesData =
		[
			new() { Id =  1, D =  2.5m,   F =  2.5,   P = 0    },
			new() { Id =  2, D =  3.5m,   F =  3.5,   P = 0    },
			new() { Id =  3, D = -2.5m,   F = -2.5,   P = 0    },
			new() { Id =  4, D = -3.5m,   F = -3.5,   P = 0    },
			new() { Id =  5, D = -0.5m,   F = -0.5,   P = 0    },
			new() { Id =  6, D =  2.4m,   F =  2.4,   P = 0    },
			new() { Id =  7, D = -2.4m,   F = -2.4,   P = 0    },
			new() { Id =  8, D =  0.125m, F =  0.125, P = 2    },
			new() { Id =  9, D = -0.375m, F = -0.375, P = 2    },
			new() { Id = 10, D =  null,   F =  null,  P = 1    },
			new() { Id = 11, D =  2.5m,   F =  2.5,   P = null },
		];

		// Round of Jet and ACE fails on a NULL precision, so RoundToEven cannot take that row there. Round does not use that
		// function: see SqlRoundNullPrecision.
		static RoundValues[] RoundValuesFor(string context)
		{
			return context.IsAnyOf(TestProvName.AllNativeAccess)
				? RoundValuesData
					.Where(r => r.P != null)
					.ToArray()
				: RoundValuesData;
		}

		[Test]
		public void SqlRoundNullPrecision([DataSources] string context)
		{
			var data = new[]
			{
				new RoundValues { Id = 1, F = 2.5,  P = null },
				new RoundValues { Id = 2, F = null, P = 1    },
				new RoundValues { Id = 3, F = null, P = null },
				new RoundValues { Id = 4, F = 2.5,  P = 0    },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Round = Sql.AsSql(Sql.Round(r.F, r.P)),
				});

			AssertQuery(query);
		}

		[Test]
		public void SqlRoundDecimalOverloads([DataSources] string context)
		{
			var rows = RoundValuesFor(context);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			AreEqualToRows(rows, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Round  = Sql.AsSql(Sql.Round(r.D)),
					ToEven = Sql.AsSql(Sql.RoundToEven(r.D)),
				}));
		}

		[ActiveIssue(6100, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException",
			ErrorMessage = "ROUND(DECIMAL, INTEGER) with non-constant precision is not supported",
			Details = "DuckDB rejects a non-constant precision for ROUND over a decimal, as in Round16; measured on DuckDB")]
		[ActiveIssue(6056, Configuration = TestProvName.AllYdb, SkipForNonLinqService = true,
			ErrorTypeName = "Grpc.Core.RpcException", ErrorMessage = "Failed to convert type: Optional<Decimal(35,13)> to Optional<Decimal(22,13)>",
			Details = "Remote context only, the same narrowing rejection as the Round29 / Round31 / Round34 gates; the direct context passes")]
		[Test]
		public void SqlRoundDecimalOverloadsColumnPrecision([DataSources] string context)
		{
			var rows = RoundValuesFor(context);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			// PostgreSQL's POWER, SQLite's REAL and the Double Round / Int / ^ of Jet and ACE return these through a double,
			// which .NET 11 converts to decimal exactly
			AreEqualToRows(rows, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					RoundPrecision  = Sql.AsSql(Sql.Round(r.D, r.P)),
					ToEvenPrecision = Sql.AsSql(Sql.RoundToEven(r.D, r.P)),
				}));
		}

		[Test]
		public void SqlRoundDoubleOverloads([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(RoundValuesFor(context));

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Round           = Sql.AsSql(Sql.Round(r.F)),
					RoundPrecision  = Sql.AsSql(Sql.Round(r.F, r.P)),
					ToEven          = Sql.AsSql(Sql.RoundToEven(r.F)),
					ToEvenPrecision = Sql.AsSql(Sql.RoundToEven(r.F, r.P)),
				});

			AssertQuery(query);
		}

		// Without Sql.AsSql a projected call whose precision is a constant is left to the client, and the client must then run
		// the method's own null-safe body - not a provider expansion that dereferences the nullable argument.
		[Test]
		public void SqlRoundDoubleOverloadsOnClient([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(RoundValuesFor(context));

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					RoundPrecision  = Sql.Round(r.F, 2),
					ToEven          = Sql.RoundToEven(r.F),
					ToEvenPrecision = Sql.RoundToEven(r.F, 2),
				});

			AssertQuery(query);
		}

		// AdoNetCore.AseClient builds a NUMERIC as mantissa * (decimal)Math.Pow(10, -scale), which .NET 11 converts exactly:
		// Sybase.Managed reads 2.5 back as 2.5000000000000001387..., no longer a midpoint (#6593). The expected side therefore
		// comes from the in-memory rows, and the tolerance absorbs the same noise on a result that keeps a fractional scale.
		void AreEqualToRows<T, TResult>(T[] rows, IQueryable<T> table, Func<IQueryable<T>, IQueryable<TResult>> query, decimal delta = FloatingPointDelta)
		{
			AreEqualWithinDelta(query(rows.AsQueryable()), query(table), delta);
		}

		sealed class MidpointValues
		{
			[PrimaryKey] public int     Id { get; set; }
			[Column    ] public decimal D  { get; set; }
			[Column    ] public double  F  { get; set; }
		}

		// Negative midpoints with an odd floor (-2.5, -0.5) are the ones a ToEven emulation built on FLOOR plus a
		// half-away ROUND gets wrong; -2.4 and -2.0 catch an away-from-zero emulation that floors a negative value.
		[Test]
		public void MathRoundNegativeMidpoints([DataSources] string context)
		{
			var data = new[]
			{
				new MidpointValues { Id = 1, D = -2.5m, F = -2.5 },
				new MidpointValues { Id = 2, D = -0.5m, F = -0.5 },
				new MidpointValues { Id = 3, D = -3.5m, F = -3.5 },
				new MidpointValues { Id = 4, D = -1.5m, F = -1.5 },
				new MidpointValues { Id = 5, D = -2.4m, F = -2.4 },
				new MidpointValues { Id = 6, D = -2.0m, F = -2.0 },
				new MidpointValues { Id = 7, D =  2.5m, F =  2.5 },
				new MidpointValues { Id = 8, D =  3.5m, F =  3.5 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			AreEqualToRows(data, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					DecimalDefault = Sql.AsSql(Math.Round(r.D)),
					DecimalToEven  = Sql.AsSql(Math.Round(r.D, MidpointRounding.ToEven)),
					DecimalAway    = Sql.AsSql(Math.Round(r.D, MidpointRounding.AwayFromZero)),
					DoubleDefault  = Sql.AsSql(Math.Round(r.F)),
					DoubleToEven   = Sql.AsSql(Math.Round(r.F, MidpointRounding.ToEven)),
					DoubleAway     = Sql.AsSql(Math.Round(r.F, MidpointRounding.AwayFromZero)),
				}));
		}

		sealed class HeadroomValues
		{
			[PrimaryKey                       ] public int     Id { get; set; }
			[Column(Precision = 18, Scale = 1)] public decimal D  { get; set; }
		}

		// Above 2^53 a double cannot hold these values, so a decimal rounding emulation that routes any arm through a
		// double loses the last digits. SQLite stores such a decimal as REAL in the first place, and the Round and Int of
		// Jet and ACE return a Double.
		[Test]
		public void MathRoundDecimalHeadroom([DataSources(TestProvName.AllSQLite, TestProvName.AllNativeAccess)] string context)
		{
			var data = new[]
			{
				new HeadroomValues { Id = 1, D = 12345678901234567.3m },
				new HeadroomValues { Id = 2, D = 12345678901234565.5m },
				new HeadroomValues { Id = 3, D = 12345678901234566.5m },
				new HeadroomValues { Id = 4, D = 20000000000000001.5m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			// Exact: a relative tolerance at this magnitude would absorb the lost digits the test is about.
			AreEqualToRows(data, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					ToEven    = Sql.AsSql(Math.Round(r.D)),
					SqlToEven = Sql.AsSql(Sql.RoundToEven(r.D)),
					Away      = Sql.AsSql(Math.Round(r.D, MidpointRounding.AwayFromZero)),
				}),
				delta: 0);
		}

		// Below Firebird 4 a decimal has at most 18 digits, and the default Decimal(18,10) has none to spare: ROUND(v * 0.5, 0) * 2
		// overflows there from about 9.2e7. Sql.RoundToEven(double) goes through that decimal, and Convert.ToInt32 through Math.Round.
		[Test]
		public void RoundToEvenLargeMidpointsInDefaultDecimal([DataSources] string context)
		{
			var data = new[]
			{
				new MidpointValues { Id = 1, D =  95000001.5m, F =  95000001.5 },
				new MidpointValues { Id = 2, D =  95000002.5m, F =  95000002.5 },
				new MidpointValues { Id = 3, D = -95000001.5m, F = -95000001.5 },
				new MidpointValues { Id = 4, D =  95000001.4m, F =  95000001.4 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			AreEqualToRows(data, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Decimal    = Sql.AsSql(Math.Round(r.D)),
					DecimalSql = Sql.AsSql(Sql.RoundToEven(r.D)),
					DoubleSql  = Sql.AsSql(Sql.RoundToEven(r.F)),
					Int32      = Sql.AsSql(Convert.ToInt32(r.D)),
				}));
		}

		sealed class FullPrecisionValues
		{
			[PrimaryKey                                                     ] public int     Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 31, Scale = 10)] public decimal D  { get; set; }
		}

		// A DECIMAL(31) that uses all its integer digits has no room for the extra digit of v * 0.5.
		[Test]
		public void RoundToEvenFullPrecisionDecimal([IncludeDataSources(true, TestProvName.AllDB2)] string context)
		{
			var data = new[]
			{
				new FullPrecisionValues { Id = 1, D = 123456789012345678901.3m },
				new FullPrecisionValues { Id = 2, D = 123456789012345678901.5m },
				new FullPrecisionValues { Id = 3, D = 123456789012345678902.5m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			AreEqualToRows(data, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					ToEven    = Sql.AsSql(Math.Round(r.D)),
					SqlToEven = Sql.AsSql(Sql.RoundToEven(r.D)),
				}),
				delta: 0);
		}

		sealed class ScaleTenValues
		{
			[PrimaryKey                                                     ] public int     Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 10)] public decimal D  { get; set; }
		}

		// The same column read as double: neither member has a decimal DataType.
		sealed class ScaleTenValuesAsDouble
		{
			[PrimaryKey                            ] public int    Id      { get; set; }
			[Column("D", DbType = "DECIMAL(18,10)")] public double Typed   { get; set; }
			[Column("D")                           ] public double Untyped { get; set; }
		}

		// ROUND(v * 0.5, 0) * 2 overflows such a column on DuckDB and below Firebird 4. DB2 and later Firebird versions have digits
		// to spare; they are here because they use the parity form too.
		[Test]
		public void RoundToEvenDecimalStoredDouble([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllDB2, TestProvName.AllDuckDB)] string context)
		{
			var data = new[]
			{
				new ScaleTenValues { Id = 1, D =  95000001.5m },
				new ScaleTenValues { Id = 2, D =  95000002.5m },
				new ScaleTenValues { Id = 3, D = -95000001.5m },
				new ScaleTenValues { Id = 4, D =  95000001.4m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = db.GetTable<ScaleTenValuesAsDouble>()
				.TableName(t.TableName)
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Typed        = Sql.AsSql(Math.Round(r.Typed)),
					Untyped      = Sql.AsSql(Math.Round(r.Untyped)),
					SqlToEven    = Sql.AsSql(Sql.RoundToEven(r.Untyped)),
					TypedInt32   = Sql.AsSql(Convert.ToInt32(r.Typed)),
					UntypedInt32 = Sql.AsSql(Convert.ToInt32(r.Untyped)),
				})
				.ToArray();

			result.ShouldBe(
			[
				new { Typed =  95000002d, Untyped =  95000002d, SqlToEven = (double?) 95000002, TypedInt32 =  95000002, UntypedInt32 =  95000002 },
				new { Typed =  95000002d, Untyped =  95000002d, SqlToEven = (double?) 95000002, TypedInt32 =  95000002, UntypedInt32 =  95000002 },
				new { Typed = -95000002d, Untyped = -95000002d, SqlToEven = (double?)-95000002, TypedInt32 = -95000002, UntypedInt32 = -95000002 },
				new { Typed =  95000001d, Untyped =  95000001d, SqlToEven = (double?) 95000001, TypedInt32 =  95000001, UntypedInt32 =  95000001 },
			]);
		}

		sealed class WideScaleValues
		{
			[PrimaryKey                                                     ] public int     Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 31, Scale = 20)] public decimal D  { get; set; }
		}

		sealed class WideScaleValuesAsDouble
		{
			[PrimaryKey                            ] public int    Id      { get; set; }
			[Column("D", DbType = "DECIMAL(31,20)")] public double Typed   { get; set; }
			[Column("D")                           ] public double Untyped { get; set; }
		}

		// The same on DB2: the scale leaves 11 integer digits, all used here, and a double still holds the midpoints exactly.
		[Test]
		public void RoundToEvenFullPrecisionDecimalStoredDouble([IncludeDataSources(true, TestProvName.AllDB2)] string context)
		{
			var data = new[]
			{
				new WideScaleValues { Id = 1, D =  95000000001.5m },
				new WideScaleValues { Id = 2, D =  95000000002.5m },
				new WideScaleValues { Id = 3, D = -95000000001.5m },
				new WideScaleValues { Id = 4, D =  95000000001.4m },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = db.GetTable<WideScaleValuesAsDouble>()
				.TableName(t.TableName)
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Typed   = Sql.AsSql(Math.Round(r.Typed)),
					Untyped = Sql.AsSql(Math.Round(r.Untyped)),
				})
				.ToArray();

			result.ShouldBe(
			[
				new { Typed =  95000000002d, Untyped =  95000000002d },
				new { Typed =  95000000002d, Untyped =  95000000002d },
				new { Typed = -95000000002d, Untyped = -95000000002d },
				new { Typed =  95000000001d, Untyped =  95000000001d },
			]);
		}

		sealed class MoneyValues
		{
			[PrimaryKey                       ] public int      Id { get; set; }
			[Column(DataType = DataType.Money)] public decimal? M  { get; set; }
			[Column                           ] public int?     P  { get; set; }
		}

		// Access: 10 ^ p is a Double, and a Currency value times a Double loses its exact midpoint (1.005 gives 1). SQL Server
		// is the control.
		[Test]
		public void SqlRoundMoneyMidpoints([IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSqlServer)] string context)
		{
			var data = new[]
			{
				new MoneyValues { Id = 1, M =  1.005m,  P = 2  },
				new MoneyValues { Id = 2, M =  1.255m,  P = 2  },
				new MoneyValues { Id = 3, M = -1.005m,  P = 2  },
				new MoneyValues { Id = 4, M =  1.0045m, P = 3  },
				new MoneyValues { Id = 5, M =  2.45m,   P = 1  },
				new MoneyValues { Id = 6, M =  1.0051m, P = 4  },
				new MoneyValues { Id = 7, M =  null,    P = 2  },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var digits = 2;

			AreEqualToRows(data, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Constant = Sql.AsSql(Sql.Round(r.M, 2)),
					Variable = Sql.AsSql(Sql.Round(r.M, digits)),
					FromRow  = Sql.AsSql(Sql.Round(r.M, r.P)),
				}));
		}

		sealed class DecimalValues
		{
			[PrimaryKey                                                    ] public int     Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 6)] public decimal M  { get; set; }
			[Column                                                        ] public int     P  { get; set; }
		}

		// Access: a Decimal value times 10 ^ p stays a Decimal, so its midpoint is exact at any precision. SQL Server is the control.
		[Test]
		public void SqlRoundDecimalMidpoints([IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSqlServer)] string context)
		{
			var data = new[]
			{
				new DecimalValues { Id = 1, M =  1.00185m,  P = 4 },
				new DecimalValues { Id = 2, M = -1.00185m,  P = 4 },
				new DecimalValues { Id = 3, M =  8.13035m,  P = 4 },
				new DecimalValues { Id = 4, M =  1.000285m, P = 5 },
				new DecimalValues { Id = 5, M =  1.005m,    P = 2 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			AreEqualToRows(data, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Constant = Sql.AsSql(Sql.Round(r.M, 4)),
					FromRow  = Sql.AsSql(Sql.Round(r.M, r.P)),
				}));
		}

		sealed class DecimalRow
		{
			[PrimaryKey                       ] public int     Id     { get; set; }
			[Column(Precision = 18, Scale = 4)] public decimal Stored { get; set; }
			[Column(Precision = 3, Scale = 2) ] public decimal Narrow { get; set; }
			[Column                           ] public int     P      { get; set; }
		}

		// The same table with its decimals read as double. Rows are written through DecimalRow, because ClickHouse cannot write a
		// double to such a column.
		sealed class DecimalRowAsDouble
		{
			[PrimaryKey                                                                                                ] public int    Id      { get; set; }
			[Column(DataType = DataType.Decimal128, Precision = 38, Scale = 4, Configuration = ProviderName.ClickHouse)]
			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 4)                                            ] public double Stored  { get; set; }
			[Column("Stored")                                                                                          ] public double Untyped { get; set; }
			[Column(DbType = "DECIMAL(3,2)")                                                                           ] public double Narrow  { get; set; }
			[Column                                                                                                    ] public int    P       { get; set; }
		}

		static readonly DecimalRow[] DecimalRows =
		[
			new DecimalRow { Id = 1, Stored =  1.005m, Narrow =  1.25m, P = 2 },
			new DecimalRow { Id = 2, Stored = -1.255m, Narrow = -2.5m,  P = 2 },
		];

		// The engine rounds a DECIMAL column exactly, whatever its CLR type: 1.005 gives 1.01, where a double gives 1. The
		// scale of the double formula need not fit the column either.
		[Test]
		public void SqlRoundDecimalStoredDouble([IncludeDataSources(true, TestProvName.AllMySql, TestProvName.AllClickHouse, TestProvName.AllDB2)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(DecimalRows);

			var result = db.GetTable<DecimalRowAsDouble>()
				.TableName(t.TableName)
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Constant = Sql.AsSql(Sql.Round(r.Stored, 2)),
					FromRow  = Sql.AsSql(Sql.Round(r.Stored, r.P)),
					Untyped  = Sql.AsSql(Sql.Round(r.Untyped, r.P)),
					Whole    = Sql.AsSql(Sql.Round(r.Narrow)),
					Narrow   = Sql.AsSql(Sql.Round(r.Narrow, 1)),
				})
				.ToArray();

			result.ShouldBe(
			[
				new { Constant = (double?) 1.01, FromRow = (double?) 1.01, Untyped = (double?) 1.01, Whole = (double?) 1, Narrow = (double?) 1.3 },
				new { Constant = (double?)-1.26, FromRow = (double?)-1.26, Untyped = (double?)-1.26, Whole = (double?)-3, Narrow = (double?)-2.5 },
			]);
		}

		// MySQL drops the cast of a decimal to double, so these round a DECIMAL in the SQL.
		[Test]
		public void SqlRoundDoubleCastFromDecimal([IncludeDataSources(true, TestProvName.AllMySql)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(DecimalRows);

			var result = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Constant        = Sql.AsSql(Sql.Round((double)r.Stored, 2)),
					FromRow         = Sql.AsSql(Sql.Round((double)r.Stored, r.P)),
					Computed        = Sql.AsSql(Sql.Round((double)r.Stored + (double)r.Stored - (double)r.Stored, 2)),
					ComputedFromRow = Sql.AsSql(Sql.Round((double)r.Stored + (double)r.Stored - (double)r.Stored, r.P)),
				})
				.ToArray();

			result.ShouldBe(
			[
				new { Constant = (double?) 1.01, FromRow = (double?) 1.01, Computed = (double?) 1.01, ComputedFromRow = (double?) 1.01 },
				new { Constant = (double?)-1.26, FromRow = (double?)-1.26, Computed = (double?)-1.26, ComputedFromRow = (double?)-1.26 },
			]);
		}

		sealed class DecimalMappings
		{
			[PrimaryKey                                                   ] public int      Id       { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 9, Scale = 3)] public decimal  Typed    { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 9, Scale = 3)] public decimal? Nullable { get; set; }
			[Column                                                       ] public decimal  Untyped  { get; set; }
			[Column(DataType = DataType.Money)                            ] public decimal  Money    { get; set; }
			[Column(DataType = DataType.Double)                           ] public decimal  AsDouble { get; set; }
			[Column(DbType = "double")                                    ] public decimal  ByDbType { get; set; }
			[Column                                                       ] public double   Real     { get; set; }
		}

		// ROUND over a DECIMAL column is right in MySQL, over a double column it is not. A decimal property can have either.
		[Test]
		public void RoundDoubleCastByColumnType([IncludeDataSources(true, TestProvName.AllMySql)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(
			[
				new DecimalMappings { Id = 1, Typed =  2.5m,   Nullable =  2.5m, Untyped =  2.5m, Money =  2.5m, AsDouble =  2.5m, ByDbType =  2.5m, Real =  2.5 },
				new DecimalMappings { Id = 2, Typed = -1.005m, Nullable = null,  Untyped = -4.5m, Money = -4.5m, AsDouble = -4.5m, ByDbType = -4.5m, Real = -4.5 },
			]);

			var columnQuery = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Whole   = Sql.AsSql(Math.Round((double)r.Typed, MidpointRounding.AwayFromZero)),
					Digits  = Sql.AsSql(Math.Round((double)r.Typed, 2, MidpointRounding.AwayFromZero)),
					Map     = Sql.AsSql(Sql.Round((double)r.Typed, 2)),
					Single  = Sql.AsSql(Math.Round((float)r.Typed, MidpointRounding.AwayFromZero)),
					Untyped = Sql.AsSql(Math.Round((double)r.Untyped, MidpointRounding.AwayFromZero)),
					Money   = Sql.AsSql(Math.Round((double)r.Money, MidpointRounding.AwayFromZero)),
				});

			var sql    = columnQuery.ToSqlQuery().Sql;
			var result = columnQuery.ToArray();

			sql.ShouldNotContain("CASE");
			result.ShouldBe(
			[
				new { Whole =  3d, Digits =  2.5,  Map = (double?) 2.5,  Single =  3d, Untyped =  3d, Money =  3d },
				new { Whole = -1d, Digits = -1.01, Map = (double?)-1.01, Single = -1d, Untyped = -5d, Money = -5d },
			]);

			t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Nullable = Sql.AsSql(Sql.Round((double?)r.Nullable, 0)),
					AsDouble = Sql.AsSql(Math.Round((double)r.AsDouble, MidpointRounding.AwayFromZero)),
					ByDbType = Sql.AsSql(Math.Round((double)r.ByDbType, MidpointRounding.AwayFromZero)),
					Computed = Sql.AsSql(Math.Round((double)(r.AsDouble + 2), MidpointRounding.AwayFromZero)),
					Text     = Sql.AsSql(Math.Round(Convert.ToDouble(Convert.ToString(r.Untyped)), MidpointRounding.AwayFromZero)),
					Real     = Sql.AsSql(Math.Round(r.Real, MidpointRounding.AwayFromZero)),
				})
				.ToArray()
				.ShouldBe(
				[
					new { Nullable = (double?)3,    AsDouble =  3d, ByDbType =  3d, Computed =  5d, Text =  3d, Real =  3d },
					new { Nullable = (double?)null, AsDouble = -5d, ByDbType = -5d, Computed = -3d, Text = -5d, Real = -5d },
				]);

			// a DECIMAL and a double column in one set operation make a double
			t
				.Where(r => r.Id == 1)
				.Select(r => new { Value = r.Typed })
				.Concat(t.Where(r => r.Id == 1).Select(r => new { Value = r.AsDouble }))
				.Select(r => Sql.AsSql(Math.Round((double)r.Value, MidpointRounding.AwayFromZero)))
				.ToArray()
				.ShouldBe([3d, 3d]);

			db.FromSqlScalar<decimal>($"SELECT 2.5E0 AS value")
				.Select(v => Sql.AsSql(Math.Round((double)v, MidpointRounding.AwayFromZero)))
				.Single()
				.ShouldBe(3d);
		}

		sealed class RealStoredDouble
		{
			[PrimaryKey                        ] public int    Id { get; set; }
			[Column(DataType = DataType.Single)] public double S  { get; set; }
		}

		// Sql.Round* go through a decimal here, and the result is a double: cast back to the column's REAL, 2.2 would be read
		// as 2.2000000476837158.
		[Test]
		public void SqlRoundRealStoredDouble([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllFirebird, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new RealStoredDouble { Id = 1, S = 2.25 } });

			t
				.Select(r => Sql.AsSql(Sql.RoundToEven(r.S, 1)))
				.Single()
				.ShouldBe(2.2);

			// only PostgreSQL takes Sql.Round through a decimal
			if (context.IsAnyOf(TestProvName.AllPostgreSQL))
			{
				t
					.Select(r => Sql.AsSql(Sql.Round(r.S, 1)))
					.Single()
					.ShouldBe(2.3);
			}
		}

		sealed class FloatValues
		{
			[PrimaryKey] public int   Id { get; set; }
			[Column    ] public float V  { get; set; }
			[Column    ] public int   P  { get; set; }
		}

		// ROUND of these providers takes a floating-point midpoint to even.
		[Test]
		public void RoundFloatAwayFromZeroMidpoints([IncludeDataSources(true, TestProvName.AllMySql, TestProvName.AllClickHouse, TestProvName.AllDB2)] string context)
		{
			var data = new[]
			{
				new FloatValues { Id = 1, V =  0.5f,   P = 0 },
				new FloatValues { Id = 2, V =  2.5f,   P = 0 },
				new FloatValues { Id = 3, V = -2.5f,   P = 0 },
				new FloatValues { Id = 4, V =  0.125f, P = 2 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Mode      = Sql.AsSql(Math.Round(r.V, MidpointRounding.AwayFromZero)),
					Whole     = Sql.AsSql(Sql.Round(r.V)),
					Precision = Sql.AsSql(Sql.Round(r.V, r.P)),
				});

			AssertQuery(query);
		}

		sealed class LargeDoubleValues
		{
			[PrimaryKey] public int    Id { get; set; }
			[Column    ] public double F  { get; set; }
		}

		// DB2 renders % as a MOD over INT, which overflows above 2147483647, so the parity form has to call MOD by name.
		[Test]
		public void RoundToEvenLargeDoubleMidpoints([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllDB2, TestProvName.AllDuckDB)] string context)
		{
			var data = new[]
			{
				new LargeDoubleValues { Id = 1, F =  2147483649.5  },
				new LargeDoubleValues { Id = 2, F =  10000000001.5 },
				new LargeDoubleValues { Id = 3, F = -10000000002.5 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					ToEven = Sql.AsSql(Math.Round(r.F)),
				});

			AssertQuery(query);
		}

		// The column of FloatValues read as double, so that the SQL does not cast it.
		sealed class FloatValuesAsDouble
		{
			[PrimaryKey                        ] public int    Id { get; set; }
			[Column(DataType = DataType.Single)] public double V  { get; set; }
		}

		// The parity form of Firebird, DB2 and DuckDB over a 32-bit float column.
		[Test]
		public void RoundToEvenRealStoredDouble([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllDB2, TestProvName.AllDuckDB)] string context)
		{
			var data = new[]
			{
				new FloatValues { Id = 1, V =  0.5f },
				new FloatValues { Id = 2, V =  2.5f },
				new FloatValues { Id = 3, V = -2.5f },
				new FloatValues { Id = 4, V = -3.5f },
				new FloatValues { Id = 5, V =  2.4f },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var result = db.GetTable<FloatValuesAsDouble>()
				.TableName(t.TableName)
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Math.Round(r.V)))
				.ToArray();

			result.ShouldBe([0d, 2d, -2d, -4d, 2d]);
		}

		// The parity form of Firebird, DB2 and DuckDB over a float, which is cast to double first. ROUND(v * 0.5, 0) * 2 gives the
		// same values here.
		[Test]
		public void RoundFloatToEvenMidpoints([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllDB2, TestProvName.AllDuckDB)] string context)
		{
			var data = new[]
			{
				new FloatValues { Id = 1, V =  0.5f },
				new FloatValues { Id = 2, V =  2.5f },
				new FloatValues { Id = 3, V = -2.5f },
				new FloatValues { Id = 4, V = -3.5f },
				new FloatValues { Id = 5, V =  2.4f },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Default = Sql.AsSql(Math.Round(r.V)),
					Mode    = Sql.AsSql(Math.Round(r.V, MidpointRounding.ToEven)),
					ToEven  = Sql.AsSql(Sql.RoundToEven(r.V)),
				});

			AssertQuery(query);
		}

		// Convert.ToXxx rounds through Math.Round, so these negative midpoints depend on the same to-even emulation.
		[Test]
		public void ConvertToInt32NegativeMidpointsRoundToEven([DataSources] string context)
		{
			var data = new[]
			{
				new MidpointValues { Id = 1, D = -2.5m, F = -2.5 },
				new MidpointValues { Id = 2, D = -0.5m, F = -0.5 },
				new MidpointValues { Id = 3, D = -3.5m, F = -3.5 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			AreEqualToRows(data, t, q => q
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					FromDecimal = Sql.AsSql(Convert.ToInt32(r.D)),
					FromDouble  = Sql.AsSql(Convert.ToInt32(r.F)),
				}));
		}

		sealed class ResidueValues
		{
			[PrimaryKey] public int    Id { get; set; }
			[Column    ] public double F  { get; set; }
			[Column    ] public int    P  { get; set; }
		}

		// Up to .NET 10, C# scales a double by a power of ten before rounding: 1.15 and 2.675 become exact ties, and 1.005
		// becomes 100.49999..., which rounds down. .NET 11 rounds the exact binary value instead (1.15 gives 1.1). The SQL
		// keeps the scaled semantics on every runtime, so the expected side computes them rather than calling Math.Round.
		static readonly ResidueValues[] ResidueRows =
		[
			new ResidueValues { Id = 1, F = 1.15,  P = 1 },
			new ResidueValues { Id = 2, F = 2.675, P = 2 },
			new ResidueValues { Id = 3, F = 1.005, P = 2 },
		];

		static double ScaledRound(double value, int digits, MidpointRounding mode)
		{
			var scale = Math.Pow(10, digits);
			return Math.Round(value * scale, mode) / scale;
		}

		// These providers round a double through a scaled formula: PostgreSQL's float8 route, and the magnitude formula of
		// MySQL, ClickHouse and DB2. On PostgreSQL the numeric route gives the same answers for these rows, because POWER
		// returns a double; MathRoundAwayFromZeroStaysOffNumeric tells the two routes apart.
		[Test]
		public void MathRoundResidueDoubleKeepsDoubleRoute([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllMySql, TestProvName.AllClickHouse, TestProvName.AllDB2)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(ResidueRows);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Away = Sql.AsSql(Math.Round(r.F, r.P, MidpointRounding.AwayFromZero)),
				});

			var expected = ResidueRows.Select(r => new
			{
				r.Id,
				Away = ScaledRound(r.F, r.P, MidpointRounding.AwayFromZero),
			});

			AreEqual(expected, query);
		}

		[ActiveIssue(6263, Configuration = TestProvName.AllDB2, ErrorMessage = "{ Id = 1, ToEven = 1.2 } <> { Id = 1, ToEven = 1.1 }",
			Details = "DB2's native ROUND(1.15, 1) on a DOUBLE returns 1.1; the scaled value is the tie 11.5, which rounds to 1.2")]
		// same providers as MathRoundResidueDoubleKeepsDoubleRoute
		[Test]
		public void MathRoundResidueDoubleToEven([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllMySql, TestProvName.AllClickHouse, TestProvName.AllDB2)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(ResidueRows);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					ToEven = Sql.AsSql(Math.Round(r.F, r.P)),
				});

			var expected = ResidueRows.Select(r => new
			{
				r.Id,
				ToEven = ScaledRound(r.F, r.P, MidpointRounding.ToEven),
			});

			AreEqual(expected, query);
		}

		// PostgreSQL's float8 to numeric cast keeps 15 significant digits, so on the numeric route of Sql.Round(double, p)
		// this value becomes 1.5 and rounds to 2. Math.Round must stay on float8 and answer 1, as C# does.
		[Test]
		public void MathRoundAwayFromZeroStaysOffNumeric([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			var data = new[]
			{
				new ResidueValues { Id = 1, F = 1.4999999999999998, P = 0 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Away = Sql.AsSql(Math.Round(r.F, r.P, MidpointRounding.AwayFromZero)),
				});

			AssertQuery(query);

			t
				.Select(r => Sql.AsSql(Sql.Round(r.F, r.P)))
				.Single()
				.ShouldBe(2);
		}

		// Firebird and SAP HANA round Sql.RoundToEven(double) through a decimal of scale 10. Firebird's cast rounds, so row 1
		// becomes 1.5 there and gives 2; SAP HANA's truncates. Row 2 becomes 2.5 either way and gives 2. Math.Round must stay on
		// the double and answer 1 and 3, as C# does.
		[Test]
		public void MathRoundToEvenStaysOffDecimal([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana)] string context)
		{
			var data = new[]
			{
				new ResidueValues { Id = 1, F = 1.49999999999, P = 0 },
				new ResidueValues { Id = 2, F = 2.50000000001, P = 0 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					ToEven = Sql.AsSql(Math.Round(r.F)),
				});

			AssertQuery(query);

			t
				.Where(r => r.Id == 2)
				.Select(r => Sql.AsSql(Sql.RoundToEven(r.F)))
				.Single()
				.ShouldBe(2);
		}

		// The power of ten that scales a double must stay a double: an integer power overflows at ten digits and is zero for
		// a negative precision. The client cannot round to a negative precision, so the results are stated. Adding 0.5 to
		// the scaled magnitude would itself round: the largest double below 0.5 and an odd integer above 2^52 would move.
		[Test]
		public void SqlRoundDoubleWidePrecision([IncludeDataSources(true, TestProvName.AllMySql, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllAccess)] string context)
		{
			var data = new[]
			{
				new ResidueValues { Id = 1, F = 1234.5678,           P = -1 },
				new ResidueValues { Id = 2, F = 1234.5678,           P = 10 },
				new ResidueValues { Id = 3, F = 0.5,                 P = 12 },
				new ResidueValues { Id = 4, F = 0.49999999999999994, P = 0  },
				new ResidueValues { Id = 5, F = 4503599627370497,    P = 0  },
				new ResidueValues { Id = 6, F = -2.5,                P = 0  },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(Sql.Round(r.F, r.P)))
				.ToList()
				.ShouldBe([1230, 1234.5678, 0.5, 0, 4503599627370497, -3]);
		}
	}
}
