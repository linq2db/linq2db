using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.Tools.EntityServices;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class CompileTests : TestBase
	{
		[Test]
		public void CompiledTest1([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, string n1, int n2) =>
				n1 + n2);

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, "1", 1), Is.EqualTo("11"));
					Assert.That(query(db, "2", 2), Is.EqualTo("22"));
				}
			}
		}

		// A compiled scalar select runs as an element query, so a collection in it has to load on that path too; the path is
		// provider-independent.
		[Test]
		public void CompiledScalarSelectWithCollection([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int take) => db.Select(() => new
			{
				Total    = db.Parent.Count(),
				Children = db.Child
					.OrderBy(c => c.ChildID)
					.Take(take)
					.ToList(),
			}));

			using var db = GetDataContext(context);

			var result = query(db, 3);

			result.Total.ShouldBe(Parent.Count());
			result.Children.Count.ShouldBe(3);
		}

		// Without a collection, too.
		[Test]
		public void CompiledScalarSelect([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int min) => db.Select(() => db.Parent.Count(p => p.ParentID >= min)));

			using var db = GetDataContext(context);

			query(db, 3)
				.ShouldBe(Parent.Count(p => p.ParentID >= 3));
			query(db, 5)
				.ShouldBe(Parent.Count(p => p.ParentID >= 5));
		}

		[Test]
		public void CompiledTakeSkipLambdaOverParameter([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int skip, int take) => db.Child
				.OrderBy(c => c.ParentID)
				.ThenBy(c => c.ChildID)
				.Skip(() => skip)
				.Take(() => take));

			using var db = GetDataContext(context);

			AreEqual(
				Child
					.OrderBy(c => c.ParentID)
					.ThenBy(c => c.ChildID)
					.Skip(2)
					.Take(3),
				query(db, 2, 3));

			// The values are the call's, not the first call's.
			AreEqual(
				Child
					.OrderBy(c => c.ParentID)
					.ThenBy(c => c.ChildID)
					.Skip(1)
					.Take(4),
				query(db, 1, 4));
		}

		[Test]
		public void CompiledWhereOverBooleanParameter([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, bool flag) => db.Child
				.Where(c => flag)
				.Select(c => c.ChildID));

			using var db = GetDataContext(context);

			query(db, false)
				.ToList()
				.ShouldBeEmpty();

			query(db, true)
				.ToList()
				.Count
				.ShouldBe(Child.Count());
		}

		// Where the provider cannot shift a date, the sum is the client's.
		[Test]
		public void CompiledDateShiftedByParameter([DataSources] string context)
		{
			var plus  = CompiledQuery.Compile((ITestDataContext db, TimeSpan ts) => db.Types.Select(t => t.DateTimeValue + ts));
			var minus = CompiledQuery.Compile((ITestDataContext db, TimeSpan ts) => db.Types.Select(t => t.DateTimeValue - ts));

			using var db = GetDataContext(context);

			var ts = TimeSpan.FromDays(1);

			// Read back, not taken from the seed: a provider's column can hold less of a second than the seed has.
			var dates = db.Types
				.Select(t => t.DateTimeValue)
				.ToList();

			AreEqual(
				dates.Select(d => d + ts),
				plus(db, ts));

			AreEqual(
				dates.Select(d => d - ts),
				minus(db, ts));

			// The duration is the call's, not the first call's, and keeps its time of day.
			var other = new TimeSpan(2, 3, 4, 5);

			AreEqual(
				dates.Select(d => d + other),
				plus(db, other));

			AreEqual(
				dates.Select(d => d - other),
				minus(db, other));
		}

		// The row holds the date, so the sum tells apart no rows the date does not, wherever it is computed.
		[Test]
		public void CompiledDateShiftedByParameterUnderDistinct([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, TimeSpan ts) => db.Types
				.Select(t => new { t.DateTimeValue, Shifted = t.DateTimeValue + ts })
				.Distinct());

			using var db = GetDataContext(context);

			var ts = new TimeSpan(2, 3, 4, 5);

			var dates = db.Types
				.Select(t => t.DateTimeValue)
				.ToList();

			AreEqual(
				dates
					.Select(d => new { DateTimeValue = d, Shifted = d + ts })
					.Distinct(),
				query(db, ts));
		}

		[Table]
		sealed class DurationRow
		{
			[PrimaryKey]                                  public int       Id     { get; set; }
			[Column(DataType = DataType.Int64)]           public TimeSpan  Ticks  { get; set; }
			[Column(DataType = DataType.Int64), Nullable] public TimeSpan? Rest   { get; set; }
			[Column]                                      public double    Factor { get; set; }
			[Column]                                      public DateTime  Date   { get; set; }

			[Column(DataType = DataType.Int64), Duration(DurationUnit.Second)]
			public TimeSpan Elapsed { get; set; }

			public static readonly DurationRow[] Data =
			[
				new() { Id = 1, Ticks = new TimeSpan(1, 2, 3),    Rest = null,                   Factor = 1.5, Date = new DateTime(2026, 5, 4, 10, 0, 0), Elapsed = new TimeSpan(0, 1, 30) },
				new() { Id = 2, Ticks = new TimeSpan(2, 3, 4, 5), Rest = TimeSpan.FromHours(3), Factor = 2.5, Date = new DateTime(2026, 5, 5, 11, 0, 0), Elapsed = new TimeSpan(0, 2, 15) },
			];
		}

		static TempTable<DurationRow> CreateDurationTable(IDataContext db)
		{
			var table = db.CreateLocalTable<DurationRow>();

			// Row by row: a bulk copy on DB2 writes the duration as the text of a time.
			foreach (var row in DurationRow.Data)
				db.Insert(row);

			return table;
		}

		// Access has no 64-bit integer.
		[Test]
		public void CompiledDateParameterShiftedByColumn([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = CreateDurationTable(db);

			var plus = CompiledQuery.Compile((ITestDataContext dc, DateTime d) => dc.GetTable<DurationRow>()
				.Select(r => new { r.Id, Value = d + r.Ticks }));

			var minus = CompiledQuery.Compile((ITestDataContext dc, DateTimeOffset d) => dc.GetTable<DurationRow>()
				.Select(r => new { r.Id, Value = d - r.Ticks }));

			var date   = new DateTime(2026, 5, 4, 10, 0, 0);
			var offset = new DateTimeOffset(date, TimeSpan.FromHours(3));

			AreEqual(
				DurationRow.Data.Select(r => new { r.Id, Value = date + r.Ticks }),
				plus(db, date));

			AreEqual(
				DurationRow.Data.Select(r => new { r.Id, Value = offset - r.Ticks }),
				minus(db, offset));
		}

		// The column counts whole seconds, the value beside it need not. Access has no 64-bit integer.
		[Test]
		public void CompiledDurationBesideColumnOfUnit([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = CreateDurationTable(db);

			var query = CompiledQuery.Compile((ITestDataContext dc, TimeSpan ts) => dc.GetTable<DurationRow>()
				.Select(r => new { r.Id, Sum = r.Elapsed + ts, Difference = r.Elapsed - ts, Reversed = ts + r.Elapsed }));

			var ts       = TimeSpan.FromSeconds(1.5);
			var expected = DurationRow.Data
				.Select(r => new { r.Id, Sum = r.Elapsed + ts, Difference = r.Elapsed - ts, Reversed = ts + r.Elapsed })
				.ToList();

			AreEqual(
				expected,
				query(db, ts));

			AreEqual(
				expected,
				table.Select(r => new { r.Id, Sum = r.Elapsed + ts, Difference = r.Elapsed - ts, Reversed = ts + r.Elapsed }));
		}

#if !NETFRAMEWORK
		// Access has no 64-bit integer.
		[Test]
		public void CompiledRatioOfDurations([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = CreateDurationTable(db);

			var query = CompiledQuery.Compile((ITestDataContext dc, TimeSpan ts) => dc.GetTable<DurationRow>()
				.Select(r => new { r.Id, Of = r.Ticks / ts, By = ts / r.Ticks }));

			var ts       = TimeSpan.FromMinutes(5);
			var expected = DurationRow.Data
				.Select(r => new { r.Id, Of = r.Ticks / ts, By = ts / r.Ticks })
				.ToList();

			AreEqual(
				expected,
				query(db, ts));

			AreEqual(
				expected,
				table.Select(r => new { r.Id, Of = r.Ticks / ts, By = ts / r.Ticks }));
		}

		// Access has no 64-bit integer.
		[Test]
		public void CompiledFactorOfDurationColumn([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = CreateDurationTable(db);

			var product = CompiledQuery.Compile((ITestDataContext dc, double f) => dc.GetTable<DurationRow>()
				.Select(r => new { r.Id, Left = r.Ticks * f, Right = f * r.Ticks, Quotient = r.Ticks / f }));

			AreEqual(
				DurationRow.Data.Select(r => new { r.Id, Left = r.Ticks * 2.5, Right = 2.5 * r.Ticks, Quotient = r.Ticks / 2.5 }),
				product(db, 2.5));

			var nested = CompiledQuery.Compile((ITestDataContext dc, double f) => dc.GetTable<DurationRow>()
				.Select(r => new { r.Id, Value = r.Ticks * (r.Factor * f) }));

			AreEqual(
				DurationRow.Data.Select(r => new { r.Id, Value = r.Ticks * (r.Factor * 2.0) }),
				nested(db, 2.0));
		}
#endif

		// The parameter is an operand of the operand. Access has no 64-bit integer.
		[Test]
		public void CompiledDateShiftedByCoalescedParameter([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = CreateDurationTable(db);

			var query = CompiledQuery.Compile((ITestDataContext dc, TimeSpan ts) => dc.GetTable<DurationRow>()
				.Select(r => new { r.Id, Value = r.Date + (r.Rest ?? ts) }));

			var ts = new TimeSpan(1, 2, 3);

			AreEqual(
				DurationRow.Data.Select(r => new { r.Id, Value = r.Date + (r.Rest ?? ts) }),
				query(db, ts));
		}

		// The client shifts the date: DATEADD of SQL Server drops the fraction.
		[Test]
		public void CompiledDateShiftedByFraction([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, double part) => db.Types
				.Select(t => new { t.ID, Days = t.DateTimeValue.AddDays(t.ID * part), Hours = t.DateTimeValue.AddHours(t.ID * part) }));

			using var db = GetDataContext(context);

			// Read back, not taken from the seed: a provider's column can hold less of a second than the seed has.
			var rows = db.Types
				.Select(t => new { t.ID, t.DateTimeValue })
				.ToList();

			AreEqual(
				rows.Select(t => new { t.ID, Days = t.DateTimeValue.AddDays(t.ID * 0.5), Hours = t.DateTimeValue.AddHours(t.ID * 0.5) }),
				query(db, 0.5));

			var captured = 0.5;

			AreEqual(
				rows.Select(t => new { t.ID, Days = t.DateTimeValue.AddDays(t.ID * captured), Hours = t.DateTimeValue.AddHours(captured) }),
				db.Types.Select(t => new { t.ID, Days = t.DateTimeValue.AddDays(t.ID * captured), Hours = t.DateTimeValue.AddHours(captured) }));
		}

		// The fraction is not lost inside a condition or a comparison either, nor by a member that compares the same date.
		[Test]
		public void CompiledDateShiftedByFractionInsideValue([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, double part, DateTime limit) => db.Types
				.Where(t => t.ID == 1)
				.Select(t => new
				{
					Chosen   = t.ID == 1 ? t.DateTimeValue.AddDays(part) : t.DateTimeValue,
					IsLater  = t.DateTimeValue.AddDays(part) > limit,
					Shifted  = t.DateTimeValue.AddDays(part),
					IsLater2 = t.DateTimeValue.AddHours(part) > limit,
				}));

			using var db = GetDataContext(context);

			var date = db.Types
				.Where(t => t.ID == 1)
				.Select(t => t.DateTimeValue)
				.Single();

			var expected = new { Chosen = date.AddDays(0.5), IsLater = true, Shifted = date.AddDays(0.5), IsLater2 = false };
			var limit    = date.AddHours(6);

			query(db, 0.5, limit)
				.Single()
				.ShouldBe(expected);

			var captured = 0.5;

			db.Types
				.Where(t => t.ID == 1)
				.Select(t => new
				{
					Chosen   = t.ID == 1 ? t.DateTimeValue.AddDays(captured) : t.DateTimeValue,
					IsLater  = t.DateTimeValue.AddDays(captured) > limit,
					Shifted  = t.DateTimeValue.AddDays(captured),
					IsLater2 = t.DateTimeValue.AddHours(captured) > limit,
				})
				.Single()
				.ShouldBe(expected);
		}

		// Where the value has to be in SQL, a provider that counts whole units shifts the date by the duration that the amount
		// makes. Access, DB2 and SAP HANA have no such shift.
		[Test]
		public void CompiledDateShiftedByFractionInSql([DataSources(TestProvName.AllAccess, ProviderName.DB2, TestProvName.AllSapHana)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ShiftedRow.Data);

			var distinct = CompiledQuery.Compile((ITestDataContext dc, double part) => dc.GetTable<ShiftedRow>()
				.Select(r => new { Days = r.Date.AddDays(part), Hours = r.Date.AddHours(r.Factor * part), Minutes = r.Date.AddMinutes(1.5) })
				.Distinct());

			var expected = ShiftedRow.Data
				.Select(r => new { Days = r.Date.AddDays(0.5), Hours = r.Date.AddHours(r.Factor * 0.5), Minutes = r.Date.AddMinutes(1.5) })
				.ToList();

			AreEqual(
				expected,
				distinct(db, 0.5));

			var captured = 0.5;

			AreEqual(
				expected,
				table
					.Select(r => new { Days = r.Date.AddDays(captured), Hours = r.Date.AddHours(r.Factor * captured), Minutes = r.Date.AddMinutes(1.5) })
					.Distinct());

			var filter = CompiledQuery.Compile((ITestDataContext dc, double part) => dc.GetTable<ShiftedRow>()
				.Where(r => r.Date.AddDays(part) == r.Later)
				.Select(r => r.Id));

			filter(db, 0.5)
				.ToList()
				.ShouldBe([1]);

			table
				.Where(r => r.Date.AddDays(captured) == r.Later)
				.Select(r => r.Id)
				.ToList()
				.ShouldBe([1]);

			table
				.Where(r => Sql.DateAdd(Sql.DateParts.Day, captured, r.Date) == r.Later)
				.Select(r => r.Id)
				.ToList()
				.ShouldBe([1]);
		}

		[Table]
		sealed class ShiftedRow
		{
			[PrimaryKey] public int      Id     { get; set; }
			[Column]     public double   Factor { get; set; }
			[Column]     public DateTime Date   { get; set; }
			[Column]     public DateTime Later  { get; set; }

			public static readonly ShiftedRow[] Data =
			[
				new() { Id = 1, Factor = 1.5, Date = new DateTime(2026, 5, 4, 10, 0, 0), Later = new DateTime(2026, 5, 4, 22, 0, 0) },
				new() { Id = 2, Factor = 2.5, Date = new DateTime(2026, 5, 5, 11, 0, 0), Later = new DateTime(2026, 5, 6, 11, 0, 0) },
			];
		}

		// The shifted date is a DISTINCT column, as it is with a captured count. Access has no 64-bit integer.
		[Test]
		public void CompiledDateShiftedByCountUnderDistinct([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = CreateDurationTable(db);

			var query = CompiledQuery.Compile((ITestDataContext dc, int count) => dc.GetTable<DurationRow>()
				.Select(r => new { Days = r.Date.AddDays(count), Months = r.Date.AddMonths(count), Added = Sql.DateAdd(Sql.DateParts.Day, count, r.Date) })
				.Distinct());

			// The count is the call's, not the first call's.
			foreach (var count in new[] { 2, 3 })
			{
				AreEqual(
					DurationRow.Data.Select(r => new { Days = r.Date.AddDays(count), Months = r.Date.AddMonths(count), Added = (DateTime?)r.Date.AddDays(count) }),
					query(db, count));
			}
		}

		[Table]
		sealed class NumberRow
		{
			[PrimaryKey] public int    Id     { get; set; }
			[Column]     public long   Long   { get; set; }
			[Column]     public int    Int    { get; set; }
			[Column]     public short  Short  { get; set; }
			[Column]     public double Double { get; set; }

			public static readonly NumberRow[] Data =
			[
				new() { Id = 1, Long = 50, Int = 7, Short = 3, Double = 1.5 },
				new() { Id = 2, Long = 60, Int = 8, Short = 4, Double = 2.5 },
				new() { Id = 3, Long = 60, Int = 8, Short = 4, Double = 2.5 },
			];
		}

		// C# widens the parameter to the type of the column. Access has no 64-bit integer.
		[Test]
		public void CompiledArithmeticOverWidenedParameter([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NumberRow.Data);

			var rows = CompiledQuery.Compile((ITestDataContext dc, int n, short s) => dc.GetTable<NumberRow>()
				.Select(r => new { r.Id, Long = r.Long * n, Rest = r.Long % n, Int = r.Int + s, Short = r.Short + s, Double = r.Double * n }));

			AreEqual(
				NumberRow.Data.Select(r => new { r.Id, Long = r.Long * 4, Rest = r.Long % 4, Int = r.Int + 2, Short = r.Short + 2, Double = r.Double * 4 }),
				rows(db, 4, 2));

			var distinct = CompiledQuery.Compile((ITestDataContext dc, int n, short s) => dc.GetTable<NumberRow>()
				.Select(r => new { Long = r.Long * n, Rest = r.Long % n, Int = r.Int + s, Short = r.Short + s, Double = r.Double * n })
				.Distinct());

			AreEqual(
				NumberRow.Data
					.Select(r => new { Long = r.Long * 4, Rest = r.Long % 4, Int = r.Int + 2, Short = r.Short + 2, Double = r.Double * 4 })
					.Distinct(),
				distinct(db, 4, 2));
		}

		// The client calculates what a member takes, so it calculates the member too. Access has no 64-bit integer.
		[Test]
		public void MembersOverValueOfClient([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NumberRow.Data);

			var date     = new DateTime(2026, 5, 4, 10, 0, 0);
			var d        = 1.25;
			var expected = NumberRow.Data
				.Select(r => new
				{
					r.Id,
					Whole    = Convert.ToInt32(r.Double % d),
					Exact    = Convert.ToDecimal(r.Double % d),
					Flag     = Convert.ToBoolean(r.Double % d),
					Shifted  = Convert.ToDateTime(date.AddDays(r.Double % d)),
					Length   = Convert.ToString(r.Double % d)!.Length,
					Replaced = ("v" + (r.Double % d))
						.Replace("v", "w"),
					Padded   = "x".PadLeft((int)(r.Double % d) + 3, '.'),
					Found    = ("v" + (r.Double % d))
						.IndexOf("v"),
					Joined   = string.Join("-", new[] { "v" + (r.Double % d), "x" }),
					Same     = ("v" + (r.Double % d))
						.Equals("v0"),
					Root     = Math.Sqrt(r.Double % d),
					Default  = Sql.ConvertTo<int>.From(r.Double % d),
				})
				.ToList();

			var query = CompiledQuery.Compile((ITestDataContext dc, double p, DateTime day) => dc.GetTable<NumberRow>()
				.Select(r => new
				{
					r.Id,
					Whole    = Convert.ToInt32(r.Double % p),
					Exact    = Convert.ToDecimal(r.Double % p),
					Flag     = Convert.ToBoolean(r.Double % p),
					Shifted  = Convert.ToDateTime(day.AddDays(r.Double % p)),
					Length   = Convert.ToString(r.Double % p)!.Length,
					Replaced = ("v" + (r.Double % p))
						.Replace("v", "w"),
					Padded   = "x".PadLeft((int)(r.Double % p) + 3, '.'),
					Found    = ("v" + (r.Double % p))
						.IndexOf("v"),
					Joined   = string.Join("-", new[] { "v" + (r.Double % p), "x" }),
					Same     = ("v" + (r.Double % p))
						.Equals("v0"),
					Root     = Math.Sqrt(r.Double % p),
					Default  = Sql.ConvertTo<int>.From(r.Double % p),
				}));

			AreEqual(
				expected,
				query(db, d, date));

			AreEqual(
				expected,
				table.Select(r => new
				{
					r.Id,
					Whole    = Convert.ToInt32(r.Double % d),
					Exact    = Convert.ToDecimal(r.Double % d),
					Flag     = Convert.ToBoolean(r.Double % d),
					Shifted  = Convert.ToDateTime(date.AddDays(r.Double % d)),
					Length   = Convert.ToString(r.Double % d)!.Length,
					Replaced = ("v" + (r.Double % d))
						.Replace("v", "w"),
					Padded   = "x".PadLeft((int)(r.Double % d) + 3, '.'),
					Found    = ("v" + (r.Double % d))
						.IndexOf("v"),
					Joined   = string.Join("-", new[] { "v" + (r.Double % d), "x" }),
					Same     = ("v" + (r.Double % d))
						.Equals("v0"),
					Root     = Math.Sqrt(r.Double % d),
					Default  = Sql.ConvertTo<int>.From(r.Double % d),
				}));

			// The value comes from an inner projection.
			AreEqual(
				expected.Select(r => new { r.Whole, r.Replaced, r.Root }),
				table
					.Select(r => new { Rest = r.Double % d })
					.Select(r => new { Whole = Convert.ToInt32(r.Rest), Replaced = ("v" + r.Rest).Replace("v", "w"), Root = Math.Sqrt(r.Rest) }));
		}

		// Not COALESCE: Informix has none over a date shifted by an interval.
		const string FirstOfKnown = "CASE WHEN {1} IS NULL THEN {1} ELSE {0} END";

		[Sql.Expression(FirstOfKnown)]
		static DateTime FirstMapped(DateTime first, DateTime second) => first;

		[Sql.Expression(FirstOfKnown, PreferServerSide = true)]
		static DateTime FirstPreferred(DateTime first, DateTime second) => first;

		[Sql.Expression(FirstOfKnown, ServerSideOnly = true)]
		static DateTime FirstOnServer(DateTime first, DateTime second) => throw new ServerSideOnlyException(nameof(FirstOnServer));

		[ServerSideOnly]
		static DateTime FirstTranslated(DateTime first, DateTime second) => throw new ServerSideOnlyException(nameof(FirstTranslated));

		sealed class FirstTranslator : MemberTranslatorBase
		{
			public FirstTranslator()
			{
				Registration.RegisterMethod((DateTime first, DateTime second) => FirstTranslated(first, second), TranslateFirst);
			}

			static Expression? TranslateFirst(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			{
				if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0], out var first)
					|| !translationContext.TranslateToSqlExpression(methodCall.Arguments[1], out var second))
				{
					return null;
				}

				var factory = translationContext.ExpressionFactory;

				return translationContext.CreatePlaceholder(factory.Condition(factory.IsNull(second), second, first), methodCall);
			}
		}

		// The client calculates a mapped function with the value it takes, unless the function is marked as server-side only: then
		// the value is calculated in SQL. Access, DB2 and SAP HANA have no shift of a date by a duration.
		[Test]
		public void MappedFunctionsOverValueOfClient([DataSources(TestProvName.AllAccess, ProviderName.DB2, TestProvName.AllSapHana)] string context)
		{
			using var db    = GetDataContext(context, o => o.UseMemberTranslator(new FirstTranslator()));
			using var table = db.CreateLocalTable(ShiftedRow.Data);

			var expected = ShiftedRow.Data
				.Select(r => new { r.Id, Mapped = r.Date.AddDays(0.5), Preferred = r.Date.AddDays(0.5), OnServer = r.Date.AddDays(0.5), Translated = r.Date.AddDays(0.5), Converted = r.Date.AddDays(0.5) })
				.ToList();

			var query = CompiledQuery.Compile((ITestDataContext dc, double part) => dc.GetTable<ShiftedRow>()
				.Select(r => new
				{
					r.Id,
					Mapped     = FirstMapped    (r.Date.AddDays(part), r.Later),
					Preferred  = FirstPreferred (r.Date.AddDays(part), r.Later),
					OnServer   = FirstOnServer  (r.Date.AddDays(part), r.Later),
					Translated = FirstTranslated(r.Date.AddDays(part), r.Later),
					Converted  = Sql.Convert(Sql.Types.DateTime, r.Date.AddDays(part)),
				}));

			AreEqual(
				expected,
				query(db, 0.5));

			var captured = 0.5;

			AreEqual(
				expected,
				table.Select(r => new
				{
					r.Id,
					Mapped     = FirstMapped    (r.Date.AddDays(captured), r.Later),
					Preferred  = FirstPreferred (r.Date.AddDays(captured), r.Later),
					OnServer   = FirstOnServer  (r.Date.AddDays(captured), r.Later),
					Translated = FirstTranslated(r.Date.AddDays(captured), r.Later),
					Converted  = Sql.Convert(Sql.Types.DateTime, r.Date.AddDays(captured)),
				}));
		}

		[Sql.Function("ABS", PreferServerSide = true)]
		static double AbsPreferred(double value) => Math.Abs(value);

		// A preference for the server does not bring to SQL what the client calculates: many a server has a remainder of whole
		// numbers only. Sql.Left has the preference too. Access has no 64-bit integer.
		[Test]
		public void PreferredFunctionsOverValueOfClient([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NumberRow.Data);

			var expected = NumberRow.Data
				.Select(r => new { r.Id, Rest = r.Double % 4, Start = "abcdef".Substring(0, (int)(r.Double % 4 * 2)) })
				.ToList();

			var query = CompiledQuery.Compile((ITestDataContext dc, int n) => dc.GetTable<NumberRow>()
				.Select(r => new { r.Id, Rest = AbsPreferred(r.Double % n), Start = Sql.Left("abcdef", (int)(r.Double % n * 2))! }));

			AreEqual(
				expected,
				query(db, 4));

			var n = 4;

			AreEqual(
				expected,
				table.Select(r => new { r.Id, Rest = AbsPreferred(r.Double % n), Start = Sql.Left("abcdef", (int)(r.Double % n * 2))! }));
		}

		[Table]
		sealed class BoundRow
		{
			[PrimaryKey]       public int       Id   { get; set; }
			[Column]           public DateTime  Date { get; set; }
			[Column, Nullable] public DateTime? Low  { get; set; }
			[Column, Nullable] public DateTime? High { get; set; }

			public static readonly BoundRow[] Data =
			[
				new() { Id = 1, Date = new DateTime(2026, 5, 4, 10, 0, 0), Low = new DateTime(2026, 5, 4, 20, 0, 0), High = new DateTime(2026, 5, 4, 23, 0, 0) },
				new() { Id = 2, Date = new DateTime(2026, 5, 4, 10, 0, 0), Low = null,                               High = new DateTime(2026, 5, 4, 23, 0, 0) },
				new() { Id = 3, Date = new DateTime(2026, 5, 4, 10, 0, 0), Low = new DateTime(2026, 5, 4, 20, 0, 0), High = null },
				new() { Id = 4, Date = new DateTime(2026, 5, 4, 10, 0, 0), Low = null,                               High = new DateTime(2026, 5, 4, 21, 0, 0) },
			];
		}

		// Only the server has BETWEEN, so the date is shifted in SQL: a comparison with a NULL bound is unknown there and true in
		// .NET. Access, DB2 and SAP HANA have no shift of a date by a duration.
		[Test]
		public void BetweenOverValueOfClient([DataSources(TestProvName.AllAccess, ProviderName.DB2, TestProvName.AllSapHana)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(BoundRow.Data);

			var expected = new[]
			{
				new { Id = 1, Within = true,  Outside = false },
				new { Id = 2, Within = false, Outside = false },
				new { Id = 3, Within = false, Outside = false },
				new { Id = 4, Within = false, Outside = true },
			};

			var query = CompiledQuery.Compile((ITestDataContext dc, double part) => dc.GetTable<BoundRow>()
				.Select(r => new
				{
					r.Id,
					Within  = Sql.Between((DateTime?)r.Date.AddDays(part), r.Low, r.High),
					Outside = Sql.NotBetween((DateTime?)r.Date.AddDays(part), r.Low, r.High),
				}));

			AreEqual(
				expected,
				query(db, 0.5));

			var captured = 0.5;

			AreEqual(
				expected,
				table.Select(r => new
				{
					r.Id,
					Within  = Sql.Between((DateTime?)r.Date.AddDays(captured), r.Low, r.High),
					Outside = Sql.NotBetween((DateTime?)r.Date.AddDays(captured), r.Low, r.High),
				}));
		}

		// Many a server has a remainder of whole numbers only. Access has no 64-bit integer.
		[Test]
		public void CompiledRemainderOfFraction([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NumberRow.Data);

			var query = CompiledQuery.Compile((ITestDataContext dc, int n, double d) => dc.GetTable<NumberRow>()
				.Select(r => new { r.Id, OfDouble = r.Double % n, ByDouble = r.Int % d, Both = r.Double % d, Reversed = d % r.Int, Inside = Math.Abs(-r.Double % n) }));

			var n        = 4;
			var d        = 1.25;
			var expected = NumberRow.Data
				.Select(r => new { r.Id, OfDouble = r.Double % n, ByDouble = r.Int % d, Both = r.Double % d, Reversed = d % r.Int, Inside = Math.Abs(-r.Double % n) })
				.ToList();

			AreEqual(
				expected,
				query(db, n, d));

			AreEqual(
				expected,
				table.Select(r => new { r.Id, OfDouble = r.Double % n, ByDouble = r.Int % d, Both = r.Double % d, Reversed = d % r.Int, Inside = Math.Abs(-r.Double % n) }));
		}

		[Table]
		sealed class FlagRow
		{
			[PrimaryKey]       public int   Id    { get; set; }
			[Column, Nullable] public bool? Maybe { get; set; }
			[Column]           public bool  Flag  { get; set; }

			public static readonly FlagRow[] Data =
			[
				new() { Id = 1, Maybe = true,  Flag = true },
				new() { Id = 2, Maybe = false, Flag = true },
				new() { Id = 3, Maybe = null,  Flag = false },
			];
		}

		// Unlike the bitwise operator of SQL, that of a bool? takes NULL and false for false. The boolean type of Sybase and Access
		// has no NULL.
		[Test]
		public void CompiledOperatorOfNullableFlag([DataSources(TestProvName.AllSybase, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(FlagRow.Data);

			var query = CompiledQuery.Compile((ITestDataContext dc, bool? flag) => dc.GetTable<FlagRow>()
				.Select(r => new { r.Id, And = r.Maybe & flag, Or = r.Maybe | flag, Mixed = r.Flag & flag, Xor = r.Maybe ^ flag }));

			foreach (var flag in new bool?[] { true, false, null })
			{
				var expected = FlagRow.Data
					.Select(r => new { r.Id, And = r.Maybe & flag, Or = r.Maybe | flag, Mixed = r.Flag & flag, Xor = r.Maybe ^ flag })
					.ToList();

				AreEqual(
					expected,
					query(db, flag));

				AreEqual(
					expected,
					table.Select(r => new { r.Id, And = r.Maybe & flag, Or = r.Maybe | flag, Mixed = r.Flag & flag, Xor = r.Maybe ^ flag }));
			}
		}

		sealed class OffsetConverter() : ValueConverter<int, int>(v => v + 100, v => v - 100, false);

		sealed class YesNoConverter() : ValueConverter<bool, string>(v => v ? "Y" : "N", v => v == "Y", false);

		[Table]
		sealed class OffsetRow
		{
			[PrimaryKey]                                                                                              public int  Id    { get; set; }
			[Column, ValueConverter(ConverterType = typeof(OffsetConverter))]                                         public int  Value { get; set; }
			[Column(DataType = DataType.VarChar, Length = 1), ValueConverter(ConverterType = typeof(YesNoConverter))] public bool Flag  { get; set; }

			public static readonly OffsetRow[] Data =
			[
				new() { Id = 1, Value = 5, Flag = true },
				new() { Id = 2, Value = 6, Flag = false },
			];
		}

		// The column stores 105 for 5, so the client calculates.
		[Test]
		public void CompiledArithmeticOverConvertedColumn([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OffsetRow.Data);

			var rows = CompiledQuery.Compile((ITestDataContext dc, int n) => dc.GetTable<OffsetRow>()
				.Select(r => new { r.Id, Sum = r.Value + n, Product = r.Value * n, Nested = r.Id + r.Value * n }));

			AreEqual(
				OffsetRow.Data.Select(r => new { r.Id, Sum = r.Value + 4, Product = r.Value * 4, Nested = r.Id + r.Value * 4 }),
				rows(db, 4));

			// A captured value is calculated with as a parameter is.
			var captured = 4;

			AreEqual(
				OffsetRow.Data.Select(r => new { r.Id, Sum = r.Value + captured, Product = r.Value * captured, Nested = r.Id + r.Value * captured }),
				table.Select(r => new { r.Id, Sum = r.Value + captured, Product = r.Value * captured, Nested = r.Id + r.Value * captured }));

			var concat = CompiledQuery.Compile((ITestDataContext dc, int n) => dc.GetTable<OffsetRow>()
				.Where(r => r.Id == 1)
				.Select(r => new { r.Id, Sum = r.Value + n })
				.Concat(dc.GetTable<OffsetRow>()
					.Where(r => r.Id == 2)
					.Select(r => new { r.Id, Sum = r.Value + n })));

			AreEqual(
				OffsetRow.Data.Select(r => new { r.Id, Sum = r.Value + 4 }),
				concat(db, 4));

			var held = CompiledQuery.Compile((ITestDataContext dc, int n) => dc.GetTable<OffsetRow>()
				.Select(r => new { r.Value, Sum = r.Value + n })
				.Distinct());

			AreEqual(
				OffsetRow.Data.Select(r => new { r.Value, Sum = r.Value + 4 }),
				held(db, 4));

			// Whatever the sum is made into.
			var inside = CompiledQuery.Compile((ITestDataContext dc, int n) => dc.GetTable<OffsetRow>()
				.Select(r => new
				{
					Abs    = Math.Abs(r.Value + n),
					Max    = Math.Max(r.Value + n, 0) + 0,
					Text   = $"{r.Value + n}",
					Joined = "v" + (r.Value + n),
					Date   = new DateTime(2026, 1, r.Value + n),
					Wide   = (long)r.Value + n,
				}));

			var expected = OffsetRow.Data
				.Select(r => new
				{
					Abs    = r.Value + 4,
					Max    = r.Value + 4,
					Text   = $"{r.Value + 4}",
					Joined = $"v{r.Value + 4}",
					Date   = new DateTime(2026, 1, r.Value + 4),
					Wide   = r.Value + 4L,
				})
				.ToList();

			AreEqual(
				expected,
				inside(db, 4));

			AreEqual(
				expected,
				table.Select(r => new
				{
					Abs    = Math.Abs(r.Value + captured),
					Max    = Math.Max(r.Value + captured, 0) + 0,
					Text   = $"{r.Value + captured}",
					Joined = "v" + (r.Value + captured),
					Date   = new DateTime(2026, 1, r.Value + captured),
					Wide   = (long)r.Value + captured,
				}));

			// A condition is not a calculation: SQL compares the column with the stored form of the value.
			var condition = CompiledQuery.Compile((ITestDataContext dc, bool flag) => dc.GetTable<OffsetRow>()
				.Select(r => new { Both = r.Flag & flag, Any = r.Flag | flag })
				.Distinct());

			AreEqual(
				OffsetRow.Data.Select(r => new { Both = r.Flag, Any = true }),
				condition(db, true));

			// The row does not hold the column the client reads.
			var refused = CompiledQuery.Compile((ITestDataContext dc, int n) => dc.GetTable<OffsetRow>()
				.Select(r => new { Sum = r.Value + n })
				.Distinct());

			Assert.That(
				() => refused(db, 4)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("compute the value after Distinct()"));
		}

		[Table]
		sealed class TimeRow
		{
			[PrimaryKey] public int      Id   { get; set; }
			[Column]     public TimeSpan Time { get; set; }

			public static readonly TimeRow[] Data =
			[
				new() { Id = 1, Time = TimeSpan.FromHours(1) },
				new() { Id = 2, Time = TimeSpan.FromHours(2) },
			];
		}

		// SQL CE and SQL Server 2005 have no type for a TimeSpan, Oracle none for the column. SQLite reads the column with today's date,
		// ClickHouse stores an interval that cannot be read as a TimeSpan.
		[Test]
		public void CompiledDurationParameterBesideTimeColumn([DataSources(TestProvName.AllSqlCe, TestProvName.AllSqlServer2005, TestProvName.AllOracle, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TimeRow.Data);

			var query = CompiledQuery.Compile((ITestDataContext dc, TimeSpan ts) => dc.GetTable<TimeRow>()
				.Select(r => new { r.Id, Sum = r.Time + ts, Difference = r.Time - ts }));

			var ts = TimeSpan.FromMinutes(30);

			AreEqual(
				TimeRow.Data.Select(r => new { r.Id, Sum = r.Time + ts, Difference = r.Time - ts }),
				query(db, ts));

			var dates = CompiledQuery.Compile((ITestDataContext dc, DateTime d) => dc.GetTable<TimeRow>()
				.Select(r => new { r.Id, Later = d + r.Time, Earlier = d - r.Time }));

			var date = new DateTime(2026, 5, 4, 10, 0, 0);

			AreEqual(
				TimeRow.Data.Select(r => new { r.Id, Later = date + r.Time, Earlier = date - r.Time }),
				dates(db, date));
		}

		[Test]
		public void CompiledDateShiftedByNullableParameter([DataSources] string context)
		{
			var plus  = CompiledQuery.Compile((ITestDataContext db, TimeSpan? ts) => db.Types.Select(t => t.DateTimeValue + ts));
			var minus = CompiledQuery.Compile((ITestDataContext db, TimeSpan? ts) => db.Types.Select(t => t.DateTimeValue - ts));

			using var db = GetDataContext(context);

			var dates = db.Types
				.Select(t => t.DateTimeValue)
				.ToList();

			foreach (var ts in new TimeSpan?[] { TimeSpan.FromDays(1), null })
			{
				AreEqual(
					dates.Select(d => d + ts),
					plus(db, ts));

				AreEqual(
					dates.Select(d => d - ts),
					minus(db, ts));
			}
		}

		[Test]
		public void CompiledTest2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).Take(n));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1).ToList(), Has.Count.EqualTo(1));
					Assert.That(query(db, 2).ToList(), Has.Count.EqualTo(2));
				}
			}
		}

		[Test]
		public void CompiledTest3([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.GetTable<Child>().Where(c => c.ParentID == n).Take(n));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1).ToList(), Has.Count.EqualTo(1));
					Assert.That(query(db, 2).ToList(), Has.Count.EqualTo(2));
				}
			}
		}

		[Test]
		public async Task CompiledTest3Async([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.GetTable<Child>().Where(c => c.ParentID == n).Take(n).ToListAsync(default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That((await query(db, 1)), Has.Count.EqualTo(1));
					Assert.That((await query(db, 2)), Has.Count.EqualTo(2));
				}
			}
		}

		[Test]
		public void CompiledTest4([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int[] n) =>
				db.GetTable<Child>().Where(c => n.Contains(c.ParentID)));

			using (var db = GetDataContext(context))
				Assert.That(query(db, new[] { 1, 2 }).ToList(), Has.Count.EqualTo(3));
		}

		[Test]
		public void CompiledTest5([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, object?[] ps) =>
				db.Parent.Where(p => p.ParentID == (int)ps[0]! && p.Value1 == (int?)ps[1]));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, new object[] { 1, 1 }).ToList(), Has.Count.EqualTo(1));
					Assert.That(query(db, new object?[] { 2, null }).ToList(), Has.Count.EqualTo(1));
				}
			}
		}

		[Test]
		public void CompiledTable1([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db) =>
				db.Child);

			using (var db = GetDataContext(context))
			{
				var _ = query(db).ToList().Count;
			}
		}

		[Test]
		public void CompiledTable2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db) =>
				db.GetTable<Child>());

			using (var db = GetDataContext(context))
				query(db).ToList();
		}

		[Test]
		[NoBaselines("Multi-threading")]
		public void ConcurrentTest1([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
			db.GetTable<Parent>().Where(p => p.ParentID == n).First().ParentID);

			const int count = 100;

			var results = new int [count, 2];

			RunConcurrently(count, n =>
			{
				using var db = GetDataContext(context);
				var id = (n % 6) + 1;
				results[n, 0] = id;
				results[n, 1] = query(db, id);
			});

			for (var i = 0; i < count; i++)
				Assert.That(results[i, 1], Is.EqualTo(results[i, 0]));
		}

		[Test]
		[NoBaselines("Multi-threading")]
		public void ConcurrentTestWithOptmization([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n, int n2) =>
				db.GetTable<Parent>().Where(p => p.ParentID == n && n == n2).First().ParentID);

			const int count = 100;

			var results = new int [count, 2];

			RunConcurrently(count, n =>
			{
				using var db = GetDataContext(context);
				var id = (n % 6) + 1;
				results[n, 0] = id;
				results[n, 1] = query(db, id, id);
			});

			for (var i = 0; i < count; i++)
				Assert.That(results[i, 1], Is.EqualTo(results[i, 0]));
		}

		[Test]
		[NoBaselines("Multi-threading")]
		public void ConcurrentTest2([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var results = new int [100,2];

			RunConcurrently(100, n =>
			{
				using var db = GetDataContext(context);
				var id = (n % 6) + 1;
				results[n, 0] = id;
				results[n, 1] = db.Parent
					.Where(p => p.ParentID == id)
					.First()
					.ParentID;
			});

			for (var i = 0; i < 100; i++)
				Assert.That(results[i, 1], Is.EqualTo(results[i, 0]));
		}

		[Test]
		[NoBaselines("Multi-threading")]
		public void ConcurrentTest3([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			const int count = 100;

			var results = new int [count,2];

			RunConcurrently(count, n =>
			{
				using var db = GetDataContext(context);
				var id = (n % 6) + 1;
				results[n, 0] = id;
				results[n, 1] = db.Parent
					.Where(p => p.ParentID == id && id >= 0)
					.First()
					.ParentID;
			});

			for (var i = 0; i < count; i++)
				Assert.That(results[i, 1], Is.EqualTo(results[i, 0]));
		}

		[Test]
		public void ParamTest1([DataSources] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Child>>((db, id) =>
				from c in db.Child
				where c.ParentID == id
				select new Child
				{
					ParentID = id,
					ChildID  = c.ChildID
				});

			using (var db = GetDataContext(context))
				Assert.That(query(db, 2).ToList(), Has.Count.EqualTo(2));
		}

		// A compiled query carries its arguments in an object?[] array that is threaded through the
		// execution context; LoadWith children run their own queries and must see those same compiled
		// arguments. Regression guard for folding the parameters array into SqlCommandExecutionContext:
		// here the one context carries both the compiled args AND the eager-load (harvester) results.
		[Test]
		public void CompiledQueryWithEagerLoad([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool combinedCommands)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int id) =>
				db.Parent
					.LoadWith(p => p.Children)
					.Where(p => p.ParentID == id));

			using var db = GetDataContext(context, o => o.UseCombinedCommands(combinedCommands));

			foreach (var id in new[] { 1, 2 })
			{
				var parent = query(db, id)
					.ToList()
					.Single();

				var childIds = parent.Children
					.Select(c => c.ChildID)
					.OrderBy(x => x)
					.ToList();

				var expectedChildIds = db.Child
					.Where(c => c.ParentID == id)
					.Select(c => c.ChildID)
					.OrderBy(x => x)
					.ToList();

				parent.ParentID.ShouldBe(id);
				childIds.ShouldBe(expectedChildIds);
			}
		}

		[Test]
		public async Task CompiledQueryWithEagerLoadAsync([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool combinedCommands)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int id) =>
				db.Parent
					.LoadWith(p => p.Children)
					.Where(p => p.ParentID == id));

			using var db = GetDataContext(context, o => o.UseCombinedCommands(combinedCommands));

			foreach (var id in new[] { 1, 2 })
			{
				var parents = await query(db, id)
					.ToListAsync();

				var parent = parents.Single();

				var childIds = parent.Children
					.Select(c => c.ChildID)
					.OrderBy(x => x)
					.ToList();

				var expectedChildIds = db.Child
					.Where(c => c.ParentID == id)
					.Select(c => c.ChildID)
					.OrderBy(x => x)
					.ToList();

				parent.ParentID.ShouldBe(id);
				childIds.ShouldBe(expectedChildIds);
			}
		}

		[Test]
		public void ElementTest1([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).First());

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1).ParentID, Is.EqualTo(1));
					Assert.That(query(db, 2).ParentID, Is.EqualTo(2));
				}
			}
		}

		[Test]
		public async Task ElementTestAsync1([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).FirstAsync(default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That((await query(db, 1)).ParentID, Is.EqualTo(1));
					Assert.That((await query(db, 2)).ParentID, Is.EqualTo(2));
				}
			}
		}

		[Test]
		public async Task ElementTestAsync2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.FirstAsync(c => c.ParentID == n, default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That((await query(db, 1)).ParentID, Is.EqualTo(1));
					Assert.That((await query(db, 2)).ParentID, Is.EqualTo(2));
				}
			}
		}

		[Test]
		public void CompiledQueryWithExpressionMethodTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query = CompiledQuery.Compile((ITestDataContext xdb, int id) => Filter(xdb, id).FirstOrDefault());

			query(db, 1);
		}

		[Test]
		public async Task CompiledQueryWithExpressionMethoAsyncdTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query = CompiledQuery.Compile((ITestDataContext xdb, int id) => Filter(xdb, id).FirstOrDefaultAsync(default));

			await query(db, 1);
		}

		[ExpressionMethod(nameof(FilterExpression))]
		private static IQueryable<Parent> Filter(ITestDataContext db, int date)
		{
			throw new ServerSideOnlyException(nameof(Filter));
		}

		static Expression<Func<ITestDataContext,int,IQueryable<Parent>>> FilterExpression()
		{
			return (db, id) =>
				from x in db.GetTable<Parent>()
				where x.ParentID == id
				orderby x.ParentID descending
				select x;
		}

		[Test]
		public void ContainsTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Select(c => c.ParentID).Contains(n));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1), Is.True);
					Assert.That(query(db, -1), Is.False);
				}
			}
		}

		[Test]
		public async Task ContainsTestAsync([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Select(c => c.ParentID).ContainsAsync(n, default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(await query(db, 1), Is.True);
					Assert.That(await query(db, -1), Is.False);
				}
			}
		}

		[Test]
		public void AnyTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Any(c => c.ParentID == n));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1), Is.True);
					Assert.That(query(db, -1), Is.False);
				}
			}
		}

		[Test]
		public async Task AnyTestAsync([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.AnyAsync(c => c.ParentID == n, default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(await query(db, 1), Is.True);
					Assert.That(await query(db, -1), Is.False);
				}
			}
		}

		[Test]
		public void AnyTest2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).Any());

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1), Is.True);
					Assert.That(query(db, -1), Is.False);
				}
			}
		}

		[Test]
		public async Task AnyTestAsync2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).AnyAsync(default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(await query(db, 1), Is.True);
					Assert.That(await query(db, -1), Is.False);
				}
			}
		}

		[Test]
		public void CountTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Count(c => c.ParentID == n));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1), Is.EqualTo(1));
					Assert.That(query(db, -1), Is.Zero);
				}
			}
		}

		[Test]
		public async Task CountTestAsync([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.LongCountAsync(c => c.ParentID == n, default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(await query(db, 1), Is.EqualTo(1L));
					Assert.That(await query(db, -1), Is.Zero);
				}
			}
		}

		[Test]
		public void CountTest2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).Count());

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1), Is.EqualTo(1));
					Assert.That(query(db, -1), Is.Zero);
				}
			}
		}

		[Test]
		public async Task CountTestAsync2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).CountAsync(default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(await query(db, 1), Is.EqualTo(1));
					Assert.That(await query(db, -1), Is.Zero);
				}
			}
		}

		[Test]
		public void MaxTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).Max(p => (int?)p.ParentID));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1), Is.EqualTo(1));
					Assert.That(query(db, -1), Is.Null);
				}
			}
		}

		// ForEachUntilAsync had no coverage anywhere in the suite, which is how ExpressionQuery.GetForEachUntilAsync came
		// to be the one enumeration path never reworked alongside its siblings. It still passes the bare Preambles field,
		// which nothing on this path assigns — and since the compiled-query argument array was folded out of
		// GetResultEnumerable's signature and into that carrier, a compiled query reaching this path finds no execution
		// context at all.
		[Test]
		public async Task CompiledQuery_ForEachUntilAsync([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int id) =>
				db.Parent.Where(p => p.ParentID == id));

			using var db = GetDataContext(context);

			var seen = new List<int>();

			// Returning false keeps the enumeration going, so this walks every matching row.
			await query(db, 1)
				.ForEachUntilAsync(p => { seen.Add(p.ParentID); return false; });

			seen.ShouldBe([1]);
		}

		[Test]
		public async Task MaxTestAsync([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).MaxAsync(p => (int?)p.ParentID, default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(await query(db, 1), Is.EqualTo(1));
					Assert.That(await query(db, -1), Is.Null);
				}
			}
		}

		[Test]
		public void MaxTest2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).Select(p => (int?)p.ParentID).Max());

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(query(db, 1), Is.EqualTo(1));
					Assert.That(query(db, -1), Is.Null);
				}
			}
		}

		[Test]
		public async Task MaxTestAsync2([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int n) =>
				db.Child.Where(c => c.ParentID == n).Select(p => (int?)p.ParentID).MaxAsync(default));

			using (var db = GetDataContext(context))
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(await query(db, 1), Is.EqualTo(1));
					Assert.That(await query(db, -1), Is.Null);
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4365")]
		public void IDataContext_CompiledQueryTest_AsList([DataSources(false)] string context)
		{
			using var db  = new TestDataConnection(context);
			using var map = new IdentityMap(db);

			var query = CompiledQuery.Compile(static (TestDataConnection db) => db.Person.Where(p => p.ID == 1).ToList());

			var result1 = query(db);
			var result2 = query(db);

			Assert.That(result2[0], Is.SameAs(result1[0]));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4365")]
		public void CustomContext_CompiledQueryCustomTest_AsList([DataSources(false)] string context)
		{
			using var db  = new TestDataCustomConnection(context);
			using var map = new IdentityMap(db);

			var query = CompiledQuery.Compile(static (TestDataCustomConnection db) => db.Person.Where(p => p.ID == 1).ToList());

			var result1 = query(db);
			var result2 = query(db);

			Assert.That(result2[0], Is.SameAs(result1[0]));
		}

		[Test]
		public void IDataContext_CompiledQueryTest([DataSources(false)] string context)
		{
			using var db  = new TestDataConnection(context);
			using var map = new IdentityMap(db);

			var query = CompiledQuery.Compile(static (TestDataConnection db) => db.Person.Where(p => p.ID == 1));

			var result1 = query(db).ToList();
			var result2 = query(db).ToList();

			Assert.That(result2[0], Is.SameAs(result1[0]));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4365")]
		public void CustomContext_CompiledQueryCustomTest([DataSources(false)] string context)
		{
			using var db  = new TestDataCustomConnection(context);
			using var map = new IdentityMap(db);

			var query = CompiledQuery.Compile(static (TestDataCustomConnection db) => db.Person.Where(p => p.ID == 1));

			var result1 = query(db).ToList();
			var result2 = query(db).ToList();

			Assert.That(result2[0], Is.SameAs(result1[0]));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5842")]
		public void LoadWithTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id && Sql.CurrentTimestamp > TestData.Date)
					.LoadWith(p => p.Children));

			using var db = GetDataContext(context);

			var parent = query(db, 1).First();
			var other  = query(db, 2).First();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parent.ParentID, Is.EqualTo(1));
				Assert.That(parent.Children, Has.Count.EqualTo(1));
				Assert.That(other.ParentID,  Is.EqualTo(2));
				Assert.That(other.Children,  Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5842")]
		public void LoadWithThenLoadTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWith(p => p.Children)
					.ThenLoad(c => c.GrandChildren));

			using var db = GetDataContext(context);

			var parent = query(db, 1).First();
			var other  = query(db, 2).First();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parent.ParentID,                 Is.EqualTo(1));
				Assert.That(parent.Children,                 Has.Count.EqualTo(1));
				Assert.That(parent.Children[0].GrandChildren, Has.Count.EqualTo(1));
				Assert.That(other.ParentID,                  Is.EqualTo(2));
				Assert.That(other.Children,                  Has.Count.EqualTo(2));
				Assert.That(other.Children[0].GrandChildren,  Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5842")]
		public void MultipleLoadWithTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWith(p => p.Children)
					.LoadWith(p => p.GrandChildren));

			using var db = GetDataContext(context);

			var parent = query(db, 1).First();
			var other  = query(db, 2).First();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parent.ParentID,      Is.EqualTo(1));
				Assert.That(parent.Children,      Has.Count.EqualTo(1));
				Assert.That(parent.GrandChildren, Has.Count.EqualTo(1));
				Assert.That(other.ParentID,       Is.EqualTo(2));
				Assert.That(other.Children,       Has.Count.EqualTo(2));
				Assert.That(other.GrandChildren,  Has.Count.EqualTo(4));
			}
		}

		[Test]
		public void CompiledLoadWithInferredResultTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// TResult infers to ILoadWithQueryable<,>, which the folded compiled table cannot satisfy -
			// it substitutes a Table<T>. Pinned here so the failure stays a diagnosable one.
			var query = CompiledQuery.Compile((ITestDataContext db, int id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWith(p => p.Children));

			using var db = GetDataContext(context);

			// Both halves matter: the declared type is what tells the reader which annotation to change,
			// and the advice is what tells them what to change it to.
			Assert.That(
				() => query(db, 1),
				Throws.TypeOf<LinqToDBException>()
					.With.Message.Contains("ILoadWithQueryable")
					.And.Message.Contains("IQueryable<T>"));
		}

		[Table]
		sealed class CompiledOutputTable
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		[Test]
		public void CompiledDeleteWithOutputTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<CompiledOutputTable>>(static (db, id) =>
				db.GetTable<CompiledOutputTable>()
					.Where(t => t.Id == id)
					.DeleteWithOutput());

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new CompiledOutputTable { Id = 1, Value = 10 },
				new CompiledOutputTable { Id = 2, Value = 20 },
			});

			var deleted = query(db, 1).ToArray();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(deleted,          Has.Length.EqualTo(1));
				Assert.That(deleted[0].Value, Is.EqualTo(10));

				// The OUTPUT rows alone do not tell DELETE ... RETURNING from a plain SELECT over the same
				// predicate - both return exactly this row.
				Assert.That(table.Select(t => t.Id).ToArray(), Is.EqualTo(new[] { 2 }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5842")]
		// Sybase excluded by https://github.com/linq2db/linq2db/issues/5865 - the element-form eager-load
		// preamble joins a derived table carrying TOP, which SybaseDataProvider already declares invalid
		// through IsJoinDerivedTableWithTakeInvalid, but the preamble reaches the provider without that
		// check running, so only the first detail row comes back.
		public void ElementFormLoadWithTest([DataSources(TestProvName.AllSybase)] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,Parent>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWith(p => p.Children)
					.First());

			using var db = GetDataContext(context);

			var parent = query(db, 1);
			var other  = query(db, 2);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parent.ParentID, Is.EqualTo(1));
				Assert.That(parent.Children, Has.Count.EqualTo(1));
				Assert.That(other.ParentID,  Is.EqualTo(2));
				Assert.That(other.Children,  Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5842")]
		// Sybase excluded by https://github.com/linq2db/linq2db/issues/5865 - see ElementFormLoadWithTest.
		public void ElementFormLoadWithThenLoadTest([DataSources(TestProvName.AllSybase)] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,Parent>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWith(p => p.Children)
					.ThenLoad(c => c.GrandChildren)
					.First());

			using var db = GetDataContext(context);

			var parent = query(db, 1);
			var other  = query(db, 2);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parent.ParentID,                  Is.EqualTo(1));
				Assert.That(parent.Children,                  Has.Count.EqualTo(1));
				Assert.That(parent.Children[0].GrandChildren, Has.Count.EqualTo(1));
				Assert.That(other.ParentID,                   Is.EqualTo(2));
				Assert.That(other.Children,                   Has.Count.EqualTo(2));
				Assert.That(other.Children[0].GrandChildren,  Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5842")]
		public void ElementFormLoadWithOpensLoadTransaction([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var queryable = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWith(p => p.Children));

			var element = CompiledQuery.Compile<ITestDataContext,int,Parent>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWith(p => p.Children)
					.First());

			var transactions = 0;

			using var db = GetDataContext(context, o => o.UseTracing(e =>
			{
				if (e.TraceInfoStep == TraceInfoStep.BeforeExecute && e.Operation == TraceOperation.BeginTransaction)
					transactions++;
			}));

			var viaQueryable   = queryable(db, 1).First();
			var afterQueryable = transactions;
			var viaElement     = element(db, 1);
			var afterElement   = transactions;
			var viaElement2    = element(db, 2);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(viaQueryable.Children, Has.Count.EqualTo(1));
				Assert.That(viaElement.Children,   Has.Count.EqualTo(1));
				Assert.That(viaElement2.Children,  Has.Count.EqualTo(2));

				Assert.That(afterQueryable, Is.EqualTo(1), "queryable form must open the implicit eager-loading transaction");
				Assert.That(afterElement,   Is.EqualTo(2), "element form must open one as well");
				Assert.That(transactions,   Is.EqualTo(3), "and must dispose it - a leak leaves the connection inside it, so the next call opens none");
			}
		}

		[Test]
		public void TwoFoldSitesOfSameTypeDoNotShareQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int id) => new
			{
				Exact  = db.Parent.Where(p => p.ParentID == id).Select(p => p.ParentID).ToList(),
				Larger = db.Parent.Where(p => p.ParentID >  id).Select(p => p.ParentID).ToList(),
			});

			using var db = GetDataContext(context);

			var result = query(db, 1);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.Exact,  Is.EqualTo(new[] { 1 }));
				Assert.That(result.Larger, Is.Not.Empty);
				Assert.That(result.Larger, Does.Not.Contain(1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void WrappedLoadWithTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWithWrapper(p => p.Children));

			using var db = GetDataContext(context);

			var parent = query(db, 1).First();
			var other  = query(db, 2).First();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parent.ParentID, Is.EqualTo(1));
				Assert.That(parent.Children, Has.Count.EqualTo(1));
				Assert.That(other.ParentID,  Is.EqualTo(2));
				Assert.That(other.Children,  Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void WrappedWhereUsesCurrentArgumentsTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID > 0)
					.WhereWrapper(p => p.ParentID == id));

			using var db = GetDataContext(context);

			var first  = query(db, 1).Select(p => p.ParentID).ToList();
			var second = query(db, 2).Select(p => p.ParentID).ToList();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(first,  Is.EqualTo(new[] { 1 }));
				Assert.That(second, Is.EqualTo(new[] { 2 }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void WrappedLoadWithOnTableTest([DataSources] string context)
		{
			// The wrapper's source is ITestDataContext.Parent, declared ITable<Parent> rather than IQueryable<Parent>.
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent.LoadWithWrapper(p => p.Children));

			using var db = GetDataContext(context);

			var parents = query(db, 1).ToList();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parents.First(p => p.ParentID == 1).Children, Has.Count.EqualTo(1));
				Assert.That(parents.First(p => p.ParentID == 2).Children, Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void WrappedWhereOnTableUsesCurrentArgumentsTest([DataSources] string context)
		{
			// Same ITable<Parent>-typed source as WrappedLoadWithOnTableTest, so the expansion takes the same
			// Table<> construction arm - but with a predicate reading ps[i], which that test's query does not.
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent.WhereWrapper(p => p.ParentID == id));

			using var db = GetDataContext(context);

			var first  = query(db, 1).Select(p => p.ParentID).ToList();
			var second = query(db, 2).Select(p => p.ParentID).ToList();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(first,  Is.EqualTo(new[] { 1 }));
				Assert.That(second, Is.EqualTo(new[] { 2 }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void MarkedWrappedLoadWithTest([DataSources] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent
					.Where(p => p.ParentID == id)
					.LoadWithMarkedWrapper(p => p.Children));

			using var db = GetDataContext(context);

			var parent = query(db, 1).First();
			var other  = query(db, 2).First();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parent.ParentID, Is.EqualTo(1));
				Assert.That(parent.Children, Has.Count.EqualTo(1));
				Assert.That(other.ParentID,  Is.EqualTo(2));
				Assert.That(other.Children,  Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void SelfReconstructingMarkedCallDoesNotRecurse([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// AsSQLite is [IsQueryable] and rebuilds Call(AsSQLite, source), so expanding it over its own source
			// returns the node it was handed - accepting that re-enters the visitor on the same shape forever.
			// Every As<Provider>() entry point has this shape, so the provider here is incidental.
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent.AsSQLite().Where(p => p.ParentID >= id));

			using var db = GetDataContext(context);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(query(db, 6).Select(p => p.ParentID).ToList(), Is.EquivalentTo(new[] { 6, 7 }));
				Assert.That(query(db, 7).Select(p => p.ParentID).ToList(), Is.EquivalentTo(new[] { 7 }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void WrapperWithLiteralArgumentTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>(static (db, id) =>
				db.Parent.Where(p => p.ParentID >= id).TakeWrapper(2));

			using var db = GetDataContext(context);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(query(db, 1).ToList(), Has.Count.EqualTo(2));
				Assert.That(query(db, 1).ToList(), Has.Count.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5854")]
		public void WrapperWithCapturedValueArgumentIsNotSupportedTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var take  = 1;
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>((db, id) =>
				db.Parent.Where(p => p.ParentID >= id).TakeWrapper(take));

			using var db = GetDataContext(context);

			// Expanding the wrapper invokes it, so a value argument is folded to a literal and baked into the
			// cached tree, where nothing reads it again - every later invocation would take the frozen value.
			// Declined instead, which leaves the call for the builder to report. Supporting it needs the folded
			// values in the compiled table's cache key, the way materialised dependent arguments already are.
			// The type alone does not identify the decline - LinqToDBException is what a mapping, provider or
			// unrelated build failure raises too, so the message is what pins it to the builder.
			Assert.That(
				() => query(db, 1).ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL."));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5844#issuecomment-5538235961")]
		public void ClosureValueSurvivesRebalancedPredicateTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// Four conjuncts is where BinaryExpressionAggregatorVisitor rebalances the tree, so the exposed
			// predicate stops matching the one Create hands the table and the closure accessor reads the wrong node.
			var id    = 2;
			var query = CompiledQuery.Compile<ITestDataContext,IEnumerable<Parent>>(d =>
				d.Parent.Where(p => p.ParentID == id && p.ParentID > 0 && p.ParentID < 1000 && p.ParentID != -1));

			Assert.That(query(db).Select(p => p.ParentID).ToList(), Is.EqualTo(new[] { 2 }));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5844#issuecomment-5538235961")]
		public void ClosureValueSurvivesRebalancedPredicateWithLoadWithTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// Same shape through the eager-loading path: preambles are initialised from the same container.
			var id    = 2;
			var query = CompiledQuery.Compile<ITestDataContext,IEnumerable<Parent>>(d =>
				d.Parent
					.Where(p => p.ParentID == id && p.ParentID > 0 && p.ParentID < 1000 && p.ParentID != -1)
					.LoadWith(p => p.Children));

			Assert.That(query(db).Single().Children, Has.Count.EqualTo(2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5844#issuecomment-5538235961")]
		public void ClosureAndArgumentSurviveRebalancedPredicateTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// Both accessor kinds in one rebalanced predicate: the argument is read out of the array, the
			// captured local by walking the tree, and only the second one depends on the two trees agreeing.
			var floor = 0;
			var query = CompiledQuery.Compile<ITestDataContext,int,IEnumerable<Parent>>((d, id) =>
				d.Parent.Where(p => p.ParentID == id && p.ParentID > floor && p.ParentID < 1000 && p.ParentID != -1));

			using (Assert.EnterMultipleScope())
			{
				Assert.That(query(db, 1).Select(p => p.ParentID).ToList(), Is.EqualTo(new[] { 1 }));
				Assert.That(query(db, 2).Select(p => p.ParentID).ToList(), Is.EqualTo(new[] { 2 }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5844#issuecomment-5538235961")]
		public void ElementFormSurvivesRebalancedPredicateTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// Symmetry guard on the path Create does not take: Execute passes CompiledExpressions itself, so
			// this shape has to stay green whether or not Create hands the table the exposed tree.
			var id    = 2;
			var query = CompiledQuery.Compile<ITestDataContext,Parent>(d =>
				d.Parent.First(p => p.ParentID == id && p.ParentID > 0 && p.ParentID < 1000 && p.ParentID != -1));

			Assert.That(query(db).ParentID, Is.EqualTo(2));
		}

		sealed class FilteredRow
		{
			[PrimaryKey] public int Id      { get; set; }
			             public bool Hidden { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5844")]
		public void QueryableFormWithValueClosingFilterTest([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var minId = 1;
			var ms    = new MappingSchema();

			// Closing over a value roots a parameter accessor at a dynamic expression. A filter comparing against
			// a constant - as every other one in the corpus does - roots none, so it never reached this.
			new FluentMappingBuilder(ms)
				.Entity<FilteredRow>()
					.HasQueryFilter((q, dc) => q.Where(r => r.Id > minId))
				.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(
			[
				new FilteredRow { Id = 1 },
				new FilteredRow { Id = 2 },
			]);

			var query = CompiledQuery.Compile<IDataContext,IEnumerable<FilteredRow>>(
				static dc => dc.GetTable<FilteredRow>());

			Assert.That(query(db).Select(r => r.Id).ToList(), Is.EquivalentTo(new[] { 2 }));
		}

		// The IgnoreFilters call - and so the [SqlQueryDependent] position its argument occupies - exists only
		// after this is expanded, which is after the compiled table has already collected its cache-key slots.
		[ExpressionMethod(nameof(VisibleRowsImpl))]
		static IQueryable<FilteredRow> VisibleRows(IDataContext db, Type ignoreFor) => throw new InvalidOperationException();

		static Expression<Func<IDataContext,Type,IQueryable<FilteredRow>>> VisibleRowsImpl()
			=> (db, ignoreFor) => db.GetTable<FilteredRow>().IgnoreFilters(ignoreFor);

		[Test]
		public void DependentArgumentCreatedByExpansionTest([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<FilteredRow>()
					.HasQueryFilter((q, dc) => q.Where(r => !r.Hidden))
				.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(
			[
				new FilteredRow { Id = 1, Hidden = false },
				new FilteredRow { Id = 2, Hidden = true  },
			]);

			var query = CompiledQuery.Compile<IDataContext,Type,IEnumerable<FilteredRow>>(
				static (dc, t) => VisibleRows(dc, t));

			var ignored = query(db, typeof(FilteredRow)).Select(r => r.Id).ToList();
			var applied = query(db, typeof(Parent)).Select(r => r.Id).ToList();

			using (Assert.EnterMultipleScope())
			{
				// Ignoring the filter for FilteredRow returns the hidden row too, ignoring it for an unrelated
				// entity leaves the filter in place - so the two invocations cannot share one cached query.
				Assert.That(ignored, Is.EquivalentTo(new[] { 1, 2 }));
				Assert.That(applied, Is.EquivalentTo(new[] { 1 }));
			}
		}

		// The IQueryable a compiled query returns, enumerated after the caller changed a [SqlQueryDependent] argument in place:
		// the query it runs follows the argument, as a new call would.
		// Query-cache behaviour, independent of the provider.
		[Test]
		public void QueryableFormDependentArgumentChangedTest(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values]                                           bool   enumeratedBefore)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<FilteredRow>()
					.HasQueryFilter((q, dc) => q.Where(r => !r.Hidden))
				.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(
			[
				new FilteredRow { Id = 1, Hidden = false },
				new FilteredRow { Id = 2, Hidden = true  },
			]);

			var query = CompiledQuery.Compile<IDataContext,Type[],IQueryable<FilteredRow>>(
				static (dc, types) => dc
					.GetTable<FilteredRow>()
					.IgnoreFilters(types));

			var types     = new[] { typeof(FilteredRow) };
			var queryable = query(db, types);

			if (enumeratedBefore)
			{
				queryable.ToList()
					.Select(r => r.Id)
					.ShouldBe([1, 2], ignoreOrder: true);
			}

			types[0] = typeof(Parent);

			queryable.ToList()
				.Select(r => r.Id)
				.ShouldBe([1], ignoreOrder: true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6352"), QueryCacheTest]
		public void CompiledIgnoreFiltersWithListOfKeys([DataSources] string context)
		{
			// a prior run of the same shape with a string[] would mask the defect through the query cache
			LinqToDB.Internal.Linq.Query.ClearCaches();

			var ms = new FluentMappingBuilder(new MappingSchema())
				.Entity<Person>()
					.HasQueryFilter("low",  p => p.ID <= 2)
					.HasQueryFilter("high", p => p.ID >= 3)
				.Build()
				.MappingSchema;

			var compiled = CompiledQuery.Compile((IDataContext dc, List<string> ignored) =>
				dc.GetTable<Person>()
					.IgnoreFilters(ignored));

			using var db = GetDataContext(context, o => o.UseMappingSchema(ms));

			var ids = compiled(db, ["high"])
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			ids.ShouldBe([1, 2]);

			var idsWithOtherKey = compiled(db, ["low"])
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			idsWithOtherKey.ShouldBe([3, 4]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6352")]
		public void NestedIgnoreFiltersWithListOfKeys([DataSources] string context)
		{
			var ms = new FluentMappingBuilder(new MappingSchema())
				.Entity<Person>()
					.HasQueryFilter("low",  p => p.ID <= 2)
					.HasQueryFilter("high", p => p.ID >= 3)
				.Build()
				.MappingSchema;

			using var db = GetDataContext(context, o => o.UseMappingSchema(ms));

			int[] GetIds(List<string> ignored)
			{
				var query =
					from d in db.GetTable<Doctor>()
					from p in db.GetTable<Person>()
						.IgnoreFilters(ignored)
					orderby p.ID
					select p.ID;

				return query.ToArray();
			}

			var ids = GetIds(["high"]);

			ids.ShouldBe([1, 2]);

			var idsWithOtherKey = GetIds(["low"]);

			idsWithOtherKey.ShouldBe([3, 4]);
		}

#if NET9_0_OR_GREATER
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6139")]
		public void CapturedArrayElementInCompiledQueryBuildTimeEvaluation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var comparers = new IEqualityComparer<string>?[] { null, null };

			// the array element is evaluated while the query is built; it must not be read from the compiled-query arguments
			var withArgument = CompiledQuery.Compile((ITestDataContext dc, int id) =>
				dc.Person
					.Where(p => p.ID == id)
					.CountBy(p => p.FirstName, comparers[1]));

			var withoutArgument = CompiledQuery.Compile((ITestDataContext dc) =>
				dc.Person
					.Where(p => p.ID == 1)
					.CountBy(p => p.FirstName, comparers[1]));

			var firstElementWithArgument = CompiledQuery.Compile((ITestDataContext dc, int id) =>
				dc.Person
					.Where(p => p.ID == id)
					.CountBy(p => p.FirstName, comparers[0]));

			using (Assert.EnterMultipleScope())
			{
				withArgument(db, 1)
					.ToArray()
					.Length
					.ShouldBe(1);

				withoutArgument(db)
					.ToArray()
					.Length
					.ShouldBe(1);

				firstElementWithArgument(db, 1)
					.ToArray()
					.Length
					.ShouldBe(1);
			}
		}
#endif
	}

	static class CompiledQueryWrapperExtensions
	{
		// Unlike LoadWithWrapper's selector, this predicate closes over a compiled argument, so it fails when
		// the expansion folds the array into the quote instead of leaving its ps[i] reads alone.
		public static IQueryable<TEntity> WhereWrapper<TEntity>(
			this IQueryable<TEntity>       source,
			Expression<Func<TEntity,bool>> predicate)
		{
			return source.Where(predicate);
		}

		// A user-defined pass-through is not on IsQueryable's declaring-type allowlist, but its IQueryable<T>
		// return type is enough for CompileQuery to fold it into the compiled table anyway. Expose then
		// expands it over its own source, so the argument-array reads inside it survive into the built tree.
		// Same body as LoadWithWrapper, marked the way #5854's notes suggested as a workaround. The marker says
		// the method composes like a queryable operator, which is not the same as the builder having a builder
		// for it - so it must reach the expansion exactly as the un-marked form does.
		[LinqToDB.Mapping.IsQueryable]
		public static IQueryable<TEntity> LoadWithMarkedWrapper<TEntity,TProperty>(
			this IQueryable<TEntity>             source,
			Expression<Func<TEntity,TProperty?>> selector)
			where TEntity : class
		{
			return source.LoadWith(selector);
		}

		// Takes a value rather than a lambda. The expansion invokes the wrapper, so such an argument is folded
		// to a literal - safe when it already is one, and the reason a closure-backed one is declined.
		public static IQueryable<TEntity> TakeWrapper<TEntity>(
			this IQueryable<TEntity> source,
			int                      count)
		{
			return source.Take(count);
		}

		public static IQueryable<TEntity> LoadWithWrapper<TEntity,TProperty>(
			this IQueryable<TEntity>             source,
			Expression<Func<TEntity,TProperty?>> selector)
			where TEntity : class
		{
			return source.LoadWith(selector);
		}
	}
}
