using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	/// <summary>
	/// A date shifted by a duration, over every combination of the column it is read from, the form the duration
	/// arrives in and the place the sum is used in. Each cell is compared with the sum the client computes from
	/// the values the table returns.
	/// </summary>
	[TestFixture]
	public class DateShiftMatrixTests : TestBase
	{
		public enum ShiftColumn
		{
			Plain,
			Typed,
			Day,
			Converted,
		}

		public enum ShiftDuration
		{
			Captured,
			CapturedNullable,
			Inlined,
			InlinedNullable,
			ColumnDifference,
		}

		public enum ShiftShape
		{
			Projection,
			FilterEqual,
			FilterGreaterOrEqual,
			Concat,
		}

		sealed class ShiftHourConverter() : ValueConverter<DateTime, DateTime>(v => v.AddHours(-1), v => v.AddHours(1), false);

		[Table]
		sealed class ShiftRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column] public DateTime Plain { get; set; }

			[Column(DataType = DataType.DateTime)]
			public DateTime Typed { get; set; }

			[Column(DataType = DataType.Date)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Date32)]
			public DateTime Day { get; set; }

			[Column(DataType = DataType.DateTime), ValueConverter(ConverterType = typeof(ShiftHourConverter))]
			public DateTime Converted { get; set; }

			[Column] public DateTime Start { get; set; }
			[Column] public DateTime End   { get; set; }
		}

		sealed class Captured
		{
			public TimeSpan  Duration;
			public TimeSpan? NullableDuration;
			public DateTime  Bound;
			public DateTime? NullableBound;
		}

		// More than a day, and a fraction of a second.
		static readonly TimeSpan Span = new(1, 2, 3, 4, 250);

		// The second row is a week earlier in every column, so no filter of the first row's sum may return it.
		static ShiftRow[] CreateRows()
		{
			var start = new DateTime(2026, 1, 1);

			var row = new ShiftRow
			{
				Id        = 1,
				Plain     = new DateTime(2026, 5, 4, 22, 10, 11, 123),
				Typed     = new DateTime(2026, 5, 4, 22, 10, 11, 123),
				Day       = new DateTime(2026, 5, 4),
				Converted = new DateTime(2026, 5, 4, 22, 10, 11),
				Start     = start,
				End       = start + Span,
			};

			return
			[
				row,
				new ShiftRow
				{
					Id        = 2,
					Plain     = row.Plain.AddDays(-7),
					Typed     = row.Typed.AddDays(-7),
					Day       = row.Day.AddDays(-7),
					Converted = row.Converted.AddDays(-7),
					Start     = row.Start,
					End       = row.End,
				},
			];
		}

		static bool IsNullable(ShiftDuration duration) => duration is ShiftDuration.CapturedNullable or ShiftDuration.InlinedNullable;

		static bool IsInlined(ShiftDuration duration) => duration is ShiftDuration.Inlined or ShiftDuration.InlinedNullable;

		static bool IsFilter(ShiftShape shape) => shape is ShiftShape.FilterEqual or ShiftShape.FilterGreaterOrEqual;

		enum Outcome
		{
			Value,
			Refused,
			RefusedByServer,
			Skipped,
		}

		// What a cell answers where the server does not add: the sum of a projection is left to the client, a filter
		// is refused. The row of a set sends the duration the client holds as a time of day, which DB2 and SAP HANA
		// refuse to add and Access adds without its days (#6853).
		static Outcome GetOutcome(string context, ShiftDuration duration, ShiftShape shape)
		{
			var isDifference = duration == ShiftDuration.ColumnDifference;

			if (context.IsAnyOf(TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess))
			{
				var isAccess = context.IsAnyOf(TestProvName.AllNativeAccess);

				if (isDifference && !isAccess)
					return Outcome.Refused;

				if (IsFilter(shape))
					return Outcome.Refused;

				if (shape == ShiftShape.Concat && !isDifference)
					return isAccess ? Outcome.Skipped : Outcome.RefusedByServer;

				return Outcome.Value;
			}

			// No date takes an interval of a fraction of a second here.
			if (isDifference && IsFilter(shape) && context.IsAnyOf(TestProvName.AllInformix))
				return Outcome.Refused;

			return Outcome.Value;
		}

		static void Run(Outcome outcome, Action cell)
		{
			switch (outcome)
			{
				case Outcome.Value:
					cell();
					break;

				case Outcome.Refused:
					Assert.That(
						() => cell(),
						Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL")
							.Or.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_Interval_Shift));
					break;

				case Outcome.RefusedByServer:
					Assert.That(() => cell(), Throws.InstanceOf<System.Data.Common.DbException>());
					break;

				case Outcome.Skipped:
					Assert.Ignore("The duration is sent as a time of day and loses its days: https://github.com/linq2db/linq2db/issues/6853");
					break;
			}
		}

		static DateTime GetValue(ShiftRow row, ShiftColumn column)
		{
			return column switch
			{
				ShiftColumn.Plain     => row.Plain,
				ShiftColumn.Typed     => row.Typed,
				ShiftColumn.Day       => row.Day,
				ShiftColumn.Converted => row.Converted,
				_                     => throw new ArgumentOutOfRangeException(nameof(column)),
			};
		}

		static Expression GetDuration(ParameterExpression row, ShiftDuration duration, Captured captured)
		{
			var holder = Expression.Constant(captured);

			return duration switch
			{
				ShiftDuration.Captured         => Expression.Field(holder, nameof(Captured.Duration)),
				ShiftDuration.CapturedNullable => Expression.Field(holder, nameof(Captured.NullableDuration)),
				ShiftDuration.Inlined          => Expression.Call(typeof(Sql), nameof(Sql.ToSql), [typeof(TimeSpan)],  Expression.Field(holder, nameof(Captured.Duration))),
				ShiftDuration.InlinedNullable  => Expression.Call(typeof(Sql), nameof(Sql.ToSql), [typeof(TimeSpan?)], Expression.Field(holder, nameof(Captured.NullableDuration))),
				ShiftDuration.ColumnDifference => Expression.Subtract(Expression.Property(row, nameof(ShiftRow.End)), Expression.Property(row, nameof(ShiftRow.Start))),
				_                              => throw new ArgumentOutOfRangeException(nameof(duration)),
			};
		}

		// The sum as the compiler writes it: over a nullable duration the date is converted and the operator lifted.
		static Expression MakeShift(Expression column, Expression duration)
		{
			if (duration.Type == typeof(TimeSpan?))
				column = Expression.Convert(column, typeof(DateTime?));

			return Expression.Add(column, duration);
		}

		[Test]
		public void Shift(
			[DataSources(false)] string        context,
			[Values]             ShiftColumn   column,
			[Values]             ShiftDuration duration,
			[Values]             ShiftShape    shape)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(CreateRows());

			var stored  = t.Single(r => r.Id == 1);
			var outcome = GetOutcome(context, duration, shape);

			if (IsNullable(duration))
				Run(outcome, () => Check<DateTime?>(t, stored, column, duration, shape));
			else
				Run(outcome, () => Check<DateTime>(t, stored, column, duration, shape));
		}

		static void Check<T>(ITable<ShiftRow> t, ShiftRow stored, ShiftColumn column, ShiftDuration duration, ShiftShape shape)
		{
			var span     = duration == ShiftDuration.ColumnDifference ? stored.End - stored.Start : Span;
			var sum      = GetValue(stored, column) + span;
			var expected = (T)(object)sum;

			var captured = new Captured
			{
				Duration         = Span,
				NullableDuration = Span,
				Bound            = sum,
				NullableBound    = sum,
			};

			var row      = Expression.Parameter(typeof(ShiftRow), "r");
			var shifted  = MakeShift(Expression.Property(row, column.ToString()), GetDuration(row, duration, captured));
			var selector = Expression.Lambda<Func<ShiftRow, T>>(shifted, row);
			var bound    = Expression.Field(
				Expression.Constant(captured),
				typeof(T) == typeof(DateTime) ? nameof(Captured.Bound) : nameof(Captured.NullableBound));

			var first = t.Where(r => r.Id == 1);

			switch (shape)
			{
				case ShiftShape.Projection:
				{
					first
						.Select(selector)
						.Single()
						.ShouldBe(expected);

					break;
				}

				case ShiftShape.FilterEqual:
				{
					t
						.Count(Expression.Lambda<Func<ShiftRow, bool>>(Expression.Equal(shifted, bound), row))
						.ShouldBe(1);

					break;
				}

				case ShiftShape.FilterGreaterOrEqual:
				{
					t
						.Count(Expression.Lambda<Func<ShiftRow, bool>>(Expression.GreaterThanOrEqual(shifted, bound), row))
						.ShouldBe(1);

					break;
				}

				case ShiftShape.Concat:
				{
					first
						.Select(selector)
						.Concat(first.Select(selector))
						.ToList()
						.ShouldBe(new List<T> { expected, expected });

					break;
				}
			}
		}

		sealed class UtcKindConverter() : ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc), false);

		sealed class TextDateConverter() : ValueConverter<DateTime, string>(
			v => v.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
			v => DateTime.ParseExact(v, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
			false);

		sealed class OffsetAsUtcConverter() : ValueConverter<DateTimeOffset, DateTime>(
			v => v.UtcDateTime,
			v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)),
			false);

		[Table]
		sealed class ConvertedShiftRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column, ValueConverter(ConverterType = typeof(UtcKindConverter))]
			public DateTime Utc { get; set; }

			[Column, ValueConverter(ConverterType = typeof(ShiftHourConverter))]
			public DateTime Hour { get; set; }

			[Column(DataType = DataType.VarChar, Length = 30), ValueConverter(ConverterType = typeof(TextDateConverter))]
			public DateTime Text { get; set; }

			[Column] public DateTime Plain { get; set; }

			// A type that holds no time of day, which the sum has.
			[Column(DataType = DataType.Date), ValueConverter(ConverterType = typeof(UtcKindConverter))]
			public DateTime Day { get; set; }

			[Column, ValueConverter(ConverterType = typeof(OffsetAsUtcConverter))]
			public DateTimeOffset Offset { get; set; }

			// Access has no 64-bit integer and keeps a duration as money.
			[Column(DataType = DataType.Int64)]
			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			[Duration(DurationUnit.Second)]
			public TimeSpan Elapsed { get; set; }
		}

		static ConvertedShiftRow[] CreateConvertedRows()
		{
			var first  = new DateTime(2026, 5, 4, 22, 10, 11);
			var second = first.AddDays(3);

			return
			[
				new() { Id = 1, Utc = first,  Hour = first,  Text = first,  Plain = first,  Day = first.Date,  Offset = new DateTimeOffset(first,  TimeSpan.FromHours(3)), Elapsed = TimeSpan.FromSeconds(90) },
				new() { Id = 2, Utc = second, Hour = second, Text = second, Plain = second, Day = second.Date, Offset = new DateTimeOffset(second, TimeSpan.FromHours(3)), Elapsed = TimeSpan.FromSeconds(90) },
			];
		}

		// A converter that stores a date leaves the server a date to add to; the value compared with the sum goes
		// through the same converter.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Interval_Shift)]
		public void ShiftOfDateStoredByConverter([DataSources(false)] string context)
		{
			var rows    = CreateConvertedRows();
			var first   = rows[0].Utc;
			var elapsed = rows[0].Elapsed;
			var ts      = new TimeSpan(1, 2, 3, 4);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			t
				.Where(r => r.Utc + r.Elapsed == first + elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Hour + r.Elapsed == first + elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Hour + r.Elapsed < first.AddDays(1))
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Utc + ts == first + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Hour + ts == first + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Hour + (TimeSpan?)ts == first + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			// The column holds no time of day; the value compared with the sum keeps its own.
			var day = first.Date;

			t
				.Where(r => r.Day + r.Elapsed == day + elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Day + ts == day + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			// The same with the sum on the right.
			t
				.Where(r => day + elapsed == r.Day + r.Elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => day + ts == r.Day + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			// The same for a duration taken off.
			t
				.Where(r => r.Hour - ts == first - ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Day - ts == day - ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			// The same for the values of a list, and with the sum under a condition.
			var bounds = new[] { day + ts, day.AddYears(1) };

			t
				.Where(r => bounds.Contains(r.Day + ts))
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => new[] { day + ts, day.AddYears(1) }.Contains(r.Day + ts))
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => (r.Id > 0 ? r.Day + ts : r.Day + elapsed) == day + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => ((DateTime?)(r.Day + ts) ?? day) == day + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			db.InlineParameters = true;

			t
				.Where(r => r.Day + r.Elapsed == day + elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			db.InlineParameters = false;

			// A date with an offset stored as a date is shifted as the date it is stored as.
			var offset = rows[0].Offset;

			t
				.Where(r => r.Offset + r.Elapsed == offset + elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Offset + ts == offset + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.OrderByDescending(r => r.Offset + r.Elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2, 1]);

			// start + (end - start) is end, so the value is compared as end is, not as start. Informix does not
			// subtract two dates.
			if (!context.IsAnyOf(TestProvName.AllInformix))
			{
				t
					.Where(r => r.Hour + (r.Plain - r.Hour) == first)
					.Select(r => r.Id)
					.ToArray()
					.ShouldBe([1]);
			}

			// The sum is compared through the converter, as its column is, so a column without one is refused beside it.
			Assert.That(
				() => t
					.Where(r => r.Utc + r.Elapsed == r.Plain)
					.Count(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("their value converters do not agree"));

			t
				.OrderByDescending(r => r.Hour + r.Elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2, 1]);

			t
				.Select(r => r.Hour + r.Elapsed)
				.Max()
				.ShouldBe(rows[1].Hour + elapsed);

			t
				.Where(r => r.Id == 1)
				.Set(r => r.Plain, r => r.Utc + r.Elapsed)
				.Set(r => r.Utc,   r => r.Utc + ts)
				.Update();

			var updated = t.Single(r => r.Id == 1);

			updated.Plain.ShouldBe(first + elapsed);
			updated.Utc.ShouldBe(first + ts);
		}

		// Read through an aggregate, the sum still has the time of day its column does not hold, and the value compared
		// with it keeps its own.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess], ErrorMessage = "The LINQ expression could not be converted to SQL")]
		public void ShiftUnderAggregateComparedWithValue([DataSources(false)] string context, [Values] bool inlineParameters)
		{
			var rows         = CreateConvertedRows();
			var day          = rows[0].Day;
			var ts           = new TimeSpan(1, 2, 3, 4);
			var bound        = day + ts;
			var elapsedBound = day + rows[0].Elapsed;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			// MySQL 5.7 compares an aggregate of a calculated date with a literal as text, with all digits of the fraction.
			db.InlineParameters = inlineParameters && !context.IsAnyOf(TestProvName.AllMySql57);

			t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Day + r.Elapsed) == elapsedBound)
				.Select(g => g.Key)
				.ToArray()
				.ShouldBe([1]);

			t
				.GroupBy(r => r.Id)
				.Where(g => elapsedBound == g.Min(r => r.Day + r.Elapsed))
				.Select(g => g.Key)
				.ToArray()
				.ShouldBe([1]);

			t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Day + ts) == bound)
				.Select(g => g.Key)
				.ToArray()
				.ShouldBe([1]);

			// Neither takes a DATE and a TIMESTAMP in one CASE.
			if (!context.IsAnyOf(TestProvName.AllFirebird, TestProvName.AllInformix))
			{
				t
					.GroupBy(r => r.Id)
					.Where(g => g.Max(r => r.Id > 0 ? r.Day + ts : r.Day) == bound)
					.Select(g => g.Key)
					.ToArray()
					.ShouldBe([1]);
			}
		}

		// The same for a sum a CTE computes, and for one only a later query of a set does.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Interval_Shift)]
		public void ShiftInCteComparedWithValue([CteContextSource(false)] string context, [Values] bool inlineParameters)
		{
			var rows         = CreateConvertedRows();
			var day          = rows[0].Day;
			var ts           = new TimeSpan(1, 2, 3, 4);
			var bound        = day + ts;
			var elapsedBound = day + rows[0].Elapsed;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			db.InlineParameters = inlineParameters;

			t
				.Select(r => new { r.Id, Sum = r.Day + r.Elapsed })
				.AsCte()
				.Where(r => r.Sum == elapsedBound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Select(r => new { r.Id, Sum = r.Day + ts })
				.AsCte()
				.Where(r => r.Sum == bound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			// Neither unites a DATE with a TIMESTAMP.
			if (!context.IsAnyOf(TestProvName.AllFirebird, TestProvName.AllInformix))
			{
				t
					.Select(r => new { r.Id, Sum = r.Day })
					.Concat(t.Select(r => new { r.Id, Sum = r.Day + ts }))
					.Where(r => r.Sum == bound)
					.Select(r => r.Id)
					.ToArray()
					.ShouldBe([1]);
			}
		}

		// Without a converter the sum is typed by no column, but another branch of the same value can be the column itself.
		// Firebird and Informix do not take a DATE and a TIMESTAMP in one CASE.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Interval_Shift)]
		public void ShiftInOneBranchComparedWithValue([DataSources(false, TestProvName.AllFirebird, TestProvName.AllInformix)] string context, [Values] bool inlineParameters)
		{
			var day   = new DateTime(2026, 5, 4);
			var ts    = new TimeSpan(1, 2, 3, 4);
			var bound = day + ts;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new ShiftRow { Id = 1, Plain = day, Typed = day, Day = day,            Converted = day, Start = day, End = day },
				new ShiftRow { Id = 2, Plain = day, Typed = day, Day = day.AddDays(3), Converted = day, Start = day, End = day },
			});

			db.InlineParameters = inlineParameters;

			t
				.Where(r => (r.Id > 0 ? r.Day + ts : r.Day) == bound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			// Sybase gives the whole CASE the type of its first branch, which has no time of day.
			if (!context.IsAnyOf(TestProvName.AllSybase))
			{
				t
					.Where(r => (r.Id < 0 ? r.Day : r.Day + ts) == bound)
					.Select(r => r.Id)
					.ToArray()
					.ShouldBe([1]);
			}
		}

		[Table]
		sealed class PreciseShiftRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTimeOffset, Precision = 0)]
			[Column(Configuration = ProviderName.Ydb, DataType = DataType.DateTime)]
			public DateTimeOffset Stamp { get; set; }

			[Column(DataType = DataType.DateTimeOffset, Precision = 0), ValueConverter(ConverterType = typeof(DateTimeAsOffsetConverter))]
			[Column(Configuration = ProviderName.Ydb, DataType = DataType.DateTime)]
			public DateTime Converted { get; set; }
		}

		[Table]
		sealed class PrecisePlainRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime2, Precision = 0)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.DateTime64, Precision = 0)]
			[Column(Configuration = ProviderName.Ydb,        DataType = DataType.DateTime)]
			public DateTime Plain { get; set; }
		}

		// Declared with whole seconds, a column does not take the fraction off the sum, nor off the value beside it,
		// whether that is captured, written in the query or kept in a list.
		[Test]
		public void ShiftOfZonedColumnDeclaredWithoutFraction([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllSqlServer2008Plus, TestProvName.AllOracle, TestProvName.AllDuckDB, ProviderName.Ydb)] string context)
		{
			var plain     = new DateTime(2026, 5, 4, 10, 11, 12);
			var stamp     = new DateTimeOffset(plain, TimeSpan.FromHours(3));
			var ts        = TimeSpan.FromMilliseconds(250);
			var bound     = plain + ts;
			var stamped   = stamp + ts;
			var bounds    = new[] { bound,   bound.AddYears(1)   };
			var stamps    = new[] { stamped, stamped.AddYears(1) };

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new PreciseShiftRow { Id = 1, Stamp = stamp,            Converted = plain            },
				new PreciseShiftRow { Id = 2, Stamp = stamp.AddDays(3), Converted = plain.AddDays(3) },
			});

			Check("Stamp ==",        r => r.Stamp + ts == stamped);
			Check("== Stamp",        r => stamped == r.Stamp + ts);
			Check("Stamp literal",   r => r.Stamp + ts == new DateTimeOffset(2026, 5, 4, 7, 11, 12, 250, TimeSpan.Zero));
			Check("literal Stamp",   r => new DateTimeOffset(2026, 5, 4, 7, 11, 12, 250, TimeSpan.Zero) == r.Stamp + ts);
			Check("Stamp list",      r => stamps.Contains(r.Stamp + ts));
			Check("Stamp array",     r => new[] { stamped, stamped.AddYears(1) }.Contains(r.Stamp + ts));

			Check("Converted ==",    r => r.Converted + ts == bound);
			Check("== Converted",    r => bound == r.Converted + ts);
			Check("Converted list",  r => bounds.Contains(r.Converted + ts));
			Check("Converted array", r => new[] { bound, bound.AddYears(1) }.Contains(r.Converted + ts));

			CheckKeys("Max Stamp",     t.GroupBy(r => r.Id).Where(g => g.Max(r => r.Stamp     + ts) == stamped).Select(g => g.Key));
			CheckKeys("Max Converted", t.GroupBy(r => r.Id).Where(g => g.Max(r => r.Converted + ts) == bound).Select(g => g.Key));

			void Check(string name, Expression<Func<PreciseShiftRow, bool>> predicate)
			{
				CheckKeys(name, t.Where(predicate).Select(r => r.Id));
			}
		}

		// The same for a date without a zone.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Interval_Shift)]
		public void ShiftOfColumnDeclaredWithoutFraction([DataSources(false)] string context, [Values] bool inlineParameters)
		{
			var plain  = new DateTime(2026, 5, 4, 10, 11, 12);
			var ts     = TimeSpan.FromMilliseconds(250);
			var bound  = plain + ts;
			var bounds = new[] { bound, bound.AddYears(1) };

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new PrecisePlainRow { Id = 1, Plain = plain            },
				new PrecisePlainRow { Id = 2, Plain = plain.AddDays(3) },
			});

			db.InlineParameters = inlineParameters;

			Check("==",      r => r.Plain + ts == bound);
			Check("== sum",  r => bound == r.Plain + ts);

			// Written into the query, the date is built by a function that PostgreSQL has since 9.4.
			if (!context.IsAnyOf(TestProvName.AllPostgreSQL93Minus))
				Check("literal", r => r.Plain + ts == new DateTime(2026, 5, 4, 10, 11, 12, 250));

			Check("list",    r => bounds.Contains(r.Plain + ts));
			Check("array",   r => new[] { bound, bound.AddYears(1) }.Contains(r.Plain + ts));

			// MySQL 5.7 compares an aggregate of a calculated date with a literal as text, with all digits of the fraction.
			if (!inlineParameters || !context.IsAnyOf(TestProvName.AllMySql57))
				CheckKeys("Max", t.GroupBy(r => r.Id).Where(g => g.Max(r => r.Plain + ts) == bound).Select(g => g.Key));

			void Check(string name, Expression<Func<PrecisePlainRow, bool>> predicate)
			{
				CheckKeys(name, t.Where(predicate).Select(r => r.Id));
			}
		}

		static void CheckKeys(string name, IQueryable<int> query)
		{
			query
				.ToArray()
				.ShouldBe([1], name);
		}

		// What a converter stores as text is not for the server to add to.
		[Test]
		public void ShiftOfTextStoredByConverter([DataSources(false)] string context)
		{
			var rows = CreateConvertedRows();
			var ts   = new TimeSpan(1, 2, 3, 4);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(rows);

			t
				.Where(r => r.Id == 1)
				.Select(r => r.Text + ts)
				.Single()
				.ShouldBe(rows[0].Text + ts);

			t
				.Where(r => r.Id == 1)
				.Select(r => r.Text + Sql.ToSql(ts))
				.Single()
				.ShouldBe(rows[0].Text + ts);

			t
				.Where(r => r.Id == 1)
				.Select(r => r.Text + Sql.ToSql((TimeSpan?)ts))
				.Single()
				.ShouldBe(rows[0].Text + ts);

			Assert.That(
				() => t
					.OrderBy(r => r.Text + ts)
					.Select(r => r.Id)
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_Interval_ShiftConverted));

			Assert.That(
				() => t
					.OrderBy(r => r.Text + r.Elapsed)
					.Select(r => r.Id)
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_Interval_ShiftConverted));
		}

		[Table]
		sealed class CoarseShiftRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(Configuration = ProviderName.PostgreSQL, DbType = "date")]
			[Column(Configuration = ProviderName.SqlServer,  DataType = DataType.DateTime2, Precision = 0)]
			[Column(Configuration = ProviderName.Sybase,     DbType = "date")]
			public DateTime Coarse { get; set; }
		}

		[Table]
		sealed class CoarseStampRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column]
			[Column(Configuration = ProviderName.SqlServer, DataType = DataType.DateTimeOffset, Precision = 0)]
			public DateTimeOffset Stamp { get; set; }
		}

		// A column made coarse by its database type or by a precision does not type the value compared with its sum.
		[Test]
		public void ShiftOfColumnMadeCoarseByDbTypeOrPrecision([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllSqlServer2008Plus, TestProvName.AllSybase)] string context)
		{
			var stored = new DateTime(2026, 5, 4);
			var stamp  = new DateTimeOffset(2026, 5, 4, 10, 11, 12, TimeSpan.FromHours(3));
			var ts     = new TimeSpan(0, 2, 3, 4, 250);
			var bound  = stored + ts;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseShiftRow { Id = 1, Coarse = stored            },
				new CoarseShiftRow { Id = 2, Coarse = stored.AddDays(3) },
			});

			t
				.Where(r => r.Coarse + ts == bound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			// Both sides made coarse would be equal as well.
			t
				.Where(r => r.Id == 1)
				.Select(r => r.Coarse + ts)
				.Single()
				.ShouldBe(bound);

			// Sybase has no date with an offset.
			if (context.IsAnyOf(TestProvName.AllSybase))
				return;

			var stampBound = stamp + ts;

			using var stamps = db.CreateLocalTable(new[]
			{
				new CoarseStampRow { Id = 1, Stamp = stamp            },
				new CoarseStampRow { Id = 2, Stamp = stamp.AddDays(3) },
			});

			stamps
				.Where(r => r.Stamp + ts == stampBound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			stamps
				.Where(r => r.Id == 1)
				.Select(r => r.Stamp + ts)
				.Single()
				.ShouldBe(stampBound);
		}

		[Table]
		sealed class NullableDurationRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column] public DateTime Plain { get; set; }

			// Access has no 64-bit integer and keeps a duration as money.
			[Column(DataType = DataType.Int64)]
			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			[Duration(DurationUnit.Second)]
			public TimeSpan? Elapsed { get; set; }
		}

		// A date plus no duration is no date, whatever the date column allows.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Interval_Shift)]
		public void ShiftByNoDurationIsNull([DataSources(false)] string context)
		{
			var plain    = new DateTime(2026, 5, 4, 22, 10, 11);
			var fallback = new DateTime(2001, 2, 3);
			var elapsed  = TimeSpan.FromSeconds(90);

			TimeSpan? none = null;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new NullableDurationRow { Id = 1, Plain = plain, Elapsed = elapsed },
				new NullableDurationRow { Id = 2, Plain = plain, Elapsed = null    },
			});

			t
				.Where(r => r.Plain + r.Elapsed == null)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2]);

			t
				.Where(r => r.Plain + r.Elapsed != null)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.OrderBy(r => r.Id)
				.Select(r => (r.Plain + r.Elapsed) ?? fallback)
				.ToArray()
				.ShouldBe([plain + elapsed, fallback]);

			t
				.Count(r => r.Plain + none == null)
				.ShouldBe(2);

			t
				.Count(r => r.Plain + none != null)
				.ShouldBe(0);

			t
				.OrderBy(r => r.Id)
				.Select(r => (r.Plain + none) ?? fallback)
				.ToArray()
				.ShouldBe([fallback, fallback]);
		}

		[Table]
		sealed class ZonedShiftRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTimeOffset)]
			public DateTime Zoned { get; set; }
		}

		internal sealed class SessionZone(DataConnection db, string reset) : IDisposable
		{
			public void Dispose() => db.Execute(reset);
		}

		// A DateTime stored with a time zone is an instant: neither the sum nor the value compared with it may be
		// read in the session's zone.
		[Test]
		public void ShiftOfZonedDateTimeInTimeZone([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllFirebird4Plus)] string context)
		{
			using var db = GetDataConnection(context);

			var first = new DateTime(2026, 5, 4, 10, 0, 0, DateTimeKind.Utc);
			var ts    = new TimeSpan(1, 2, 3, 4);
			var bound = first + ts;

			var (setZone, resetZone) = context.IsAnyOf(TestProvName.AllFirebird)
				? ("SET TIME ZONE '{0}'",  "SET TIME ZONE LOCAL")
				: ("SET TimeZone = '{0}'", "RESET TimeZone");

			// The rows are written as literals without a zone, so they are stored while the session is in UTC.
			db.Execute(string.Format(CultureInfo.InvariantCulture, setZone, "UTC"));

			// The zone belongs to the session, which other tests get from the pool.
			using var restoreZone = new SessionZone(db, resetZone);

			using var t = db.CreateLocalTable(new[]
			{
				new ZonedShiftRow { Id = 1, Zoned = first              },
				new ZonedShiftRow { Id = 2, Zoned = first.AddHours(9)  },
				new ZonedShiftRow { Id = 3, Zoned = first.AddHours(-9) },
			});

			db.Execute(string.Format(CultureInfo.InvariantCulture, setZone, "Asia/Tokyo"));

			// The Firebird client does not send a DateTime as a value with a time zone, and a literal is written without
			// one, so there only the value read back is compared.
			if (context.IsAnyOf(TestProvName.AllFirebird))
			{
				var read = t
					.Where(r => r.Id == 1)
					.Select(r => r.Zoned)
					.Single();

				t
					.Where(r => r.Id == 1)
					.Select(r => r.Zoned + ts)
					.Single()
					.ShouldBe(read + ts);

				return;
			}

			// The column itself is found by its instant, so the sum has to be.
			t
				.Where(r => r.Zoned == first)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Zoned + ts == bound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Zoned + Sql.ToSql(ts) == bound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Zoned + ts >= bound)
				.OrderBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1, 2]);

			// Read as the column itself is read, whatever kind the provider gives a DateTime it returns.
			var stored = t
				.Where(r => r.Id == 1)
				.Select(r => r.Zoned)
				.Single();

			t
				.Where(r => r.Id == 1)
				.Select(r => r.Zoned + ts)
				.Single()
				.ShouldBe(stored + ts);
		}

		sealed class DateTimeAsOffsetConverter() : ValueConverter<DateTime, DateTimeOffset>(
			v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Unspecified), StampOffset),
			v => v.ToOffset(StampOffset).DateTime,
			false);

		// Not the offset of UTC, which a machine running in UTC would not tell from its own.
		static readonly TimeSpan StampOffset = TimeSpan.FromHours(9);

		[Table]
		sealed class StampShiftRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTimeOffset), ValueConverter(ConverterType = typeof(DateTimeAsOffsetConverter))]
			public DateTime Stamp { get; set; }

			[Column] public DateTime Start { get; set; }
			[Column] public DateTime End   { get; set; }
		}

		// A date stored with an offset by a converter is shifted as it is stored, and the sum is read, compared and
		// assigned through the converter, whatever time zone the machine and the session are in.
		[Test]
		public void ShiftOfDateTimeStoredAsOffset([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllSqlServer2008Plus, TestProvName.AllDuckDB, TestProvName.AllOracle, TestProvName.AllSQLite)] string context)
		{
			var stamp = new DateTime(2026, 6, 1, 10, 0, 0);
			var start = new DateTime(2026, 5, 4, 1, 0, 0);
			var span  = new TimeSpan(5, 30, 0);
			var bound = stamp + span;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new StampShiftRow { Id = 1, Stamp = stamp,            Start = start, End = start + span },
				new StampShiftRow { Id = 2, Stamp = stamp.AddDays(3), Start = start, End = start + span },
			});

			// SQLite keeps a date with an offset as text, and shifts none, stored by a converter or not.
			if (context.IsAnyOf(TestProvName.AllSQLite))
			{
				Assert.That(
					() => t.Count(r => r.Stamp + (r.End - r.Start) == bound),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

				Assert.That(
					() => t.Count(r => r.Stamp + span == bound),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

				// A projection reads the column through the converter and adds on the client.
				t
					.Where(r => r.Id == 1)
					.Select(r => r.Stamp + (r.End - r.Start))
					.Single()
					.ShouldBe(bound);

				t
					.Where(r => r.Id == 1)
					.Select(r => r.Stamp + span)
					.Single()
					.ShouldBe(bound);

				t
					.Where(r => r.Id == 1)
					.Select(r => r.Stamp + (r.End - r.Start))
					.Concat(t.Where(r => r.Id == 1).Select(r => r.Stamp + (r.End - r.Start)))
					.ToList()
					.ShouldBe([bound, bound]);

				return;
			}

			t
				.Count(r => r.Stamp + (r.End - r.Start) == bound)
				.ShouldBe(1);

			t
				.OrderByDescending(r => r.Stamp + (r.End - r.Start))
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2, 1]);

			t
				.Where(r => r.Id == 1)
				.Select(r => r.Stamp + (r.End - r.Start))
				.Single()
				.ShouldBe(bound);

			t
				.Where(r => r.Id == 1)
				.Select(r => Sql.AsSql(r.Stamp + (r.End - r.Start)))
				.Single()
				.ShouldBe(bound);

			TimeSpan? none = null;

			t
				.Count(r => r.Stamp + none == null)
				.ShouldBe(2);

			t
				.Where(r => r.Id == 1)
				.Select(r => r.Stamp + span)
				.Single()
				.ShouldBe(bound);

			t
				.Where(r => r.Id == 1)
				.Select(r => Sql.AsSql(r.Stamp + span))
				.Single()
				.ShouldBe(bound);

			t
				.Where(r => r.Stamp + span == bound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Id == 1)
				.Set(r => r.Stamp, r => r.Stamp + span)
				.Update();

			t
				.Where(r => r.Id == 1)
				.Select(r => r.Stamp)
				.Single()
				.ShouldBe(bound);
		}

		[Table]
		sealed class CoarseOffsetShiftRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime), ValueConverter(ConverterType = typeof(OffsetAsUtcConverter))]
			public DateTimeOffset Stamp { get; set; }

			[Column(DataType = DataType.Date), ValueConverter(ConverterType = typeof(OffsetAsUtcConverter))]
			public DateTimeOffset Day { get; set; }

			// Access has no 64-bit integer and keeps a duration as money.
			[Column(DataType = DataType.Int64)]
			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			[Duration(DurationUnit.Second)]
			public TimeSpan Elapsed { get; set; }
		}

		// A date with an offset stored as a date in a column of a coarse type: the column is widened as a date is, and
		// the sum is read and compared through the converter, on either side of the comparison.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Interval_Shift)]
		public void ShiftOfOffsetStoredInCoarseColumn([DataSources(false)] string context)
		{
			// Offsets other than UTC's, and a day that is midnight in UTC, which is what the column keeps.
			var stamp   = new DateTimeOffset(2026, 5, 4, 12, 10, 11, TimeSpan.FromHours(3));
			var day     = new DateTimeOffset(2026, 5, 4, 3, 0, 0, TimeSpan.FromHours(3));
			var elapsed = TimeSpan.FromSeconds(90);
			var ts      = new TimeSpan(1, 2, 3, 4);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseOffsetShiftRow { Id = 1, Stamp = stamp,            Day = day,            Elapsed = elapsed },
				new CoarseOffsetShiftRow { Id = 2, Stamp = stamp.AddDays(3), Day = day.AddDays(3), Elapsed = elapsed },
			});

			var dayBound = day + elapsed;

			t
				.Where(r => r.Day + r.Elapsed == dayBound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => dayBound == r.Day + r.Elapsed)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			dayBound = day + ts;

			t
				.Where(r => r.Day + ts == dayBound)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => dayBound == r.Day + ts)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			var shifted = t
				.Where(r => r.Id == 1)
				.Select(r => new { Stamp = r.Stamp + ts, Day = r.Day + ts, ByColumn = r.Stamp + r.Elapsed })
				.Single();

			shifted.Stamp.ShouldBe(stamp + ts);
			shifted.Stamp.Offset.ShouldBe(TimeSpan.Zero);
			shifted.Day.ShouldBe(day + ts);
			shifted.ByColumn.ShouldBe(stamp + elapsed);

			// A column that holds whole seconds does not take the fraction off the sum.
			if (context.IsAnyOf(TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer2008Plus, ProviderName.Ydb))
			{
				var fraction = TimeSpan.FromMilliseconds(250);

				t
					.Where(r => r.Id == 1)
					.Select(r => r.Stamp + fraction)
					.Single()
					.ShouldBe(stamp + fraction);
			}
		}

		[Test]
		public void CompiledShift(
			[DataSources(false)] string      context,
			[Values]             ShiftColumn column,
			[Values]             bool        isNullable,
			[Values]             bool        isFilter)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(CreateRows());

			var stored  = t.Single(r => r.Id == 1);
			var sum     = GetValue(stored, column) + Span;
			var outcome = GetOutcome(context, ShiftDuration.Captured, isFilter ? ShiftShape.FilterEqual : ShiftShape.Projection);

			var other   = Span + TimeSpan.FromHours(1);

			if (isNullable)
				Run(outcome, () => CheckCompiled<TimeSpan?, DateTime?>(db, column, isFilter, Span, other, sum));
			else
				Run(outcome, () => CheckCompiled<TimeSpan, DateTime>(db, column, isFilter, Span, other, sum));
		}

		// The second call has another duration: the duration is the call's, not the first call's.
		static void CheckCompiled<TDuration, T>(IDataContext db, ShiftColumn column, bool isFilter, TDuration duration, TDuration other, T expected)
		{
			var context   = Expression.Parameter(typeof(IDataContext), "db");
			var parameter = Expression.Parameter(typeof(TDuration), "p");
			var row       = Expression.Parameter(typeof(ShiftRow), "r");
			var shifted   = MakeShift(Expression.Property(row, column.ToString()), parameter);
			var table     = Expression.Call(typeof(DataExtensions), nameof(DataExtensions.GetTable), [typeof(ShiftRow)], context);

			if (isFilter)
			{
				var predicate = Expression.Lambda<Func<ShiftRow, bool>>(Expression.Equal(shifted, Expression.Constant(expected, typeof(T))), row);
				var filtered  = Expression.Call(typeof(Queryable), nameof(Queryable.Where), [typeof(ShiftRow)], table, Expression.Quote(predicate));
				var query     = CompiledQuery.Compile(Expression.Lambda<Func<IDataContext, TDuration, IQueryable<ShiftRow>>>(filtered, context, parameter));

				query(db, duration)
					.Count()
					.ShouldBe(1);

				query(db, other)
					.Count()
					.ShouldBe(0);
			}
			else
			{
				var isFirst  = Expression.Lambda<Func<ShiftRow, bool>>(Expression.Equal(Expression.Property(row, nameof(ShiftRow.Id)), Expression.Constant(1)), row);
				var first    = Expression.Call(typeof(Queryable), nameof(Queryable.Where), [typeof(ShiftRow)], table, Expression.Quote(isFirst));
				var selector = Expression.Lambda<Func<ShiftRow, T>>(shifted, row);
				var selected = Expression.Call(typeof(Queryable), nameof(Queryable.Select), [typeof(ShiftRow), typeof(T)], first, Expression.Quote(selector));
				var query    = CompiledQuery.Compile(Expression.Lambda<Func<IDataContext, TDuration, IQueryable<T>>>(selected, context, parameter));

				query(db, duration)
					.Single()
					.ShouldBe(expected);

				query(db, other)
					.Single()
					.ShouldNotBe(expected);
			}
		}
	}
}
