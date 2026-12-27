using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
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

		static ShiftRow CreateRow()
		{
			var start = new DateTime(2026, 1, 1);

			return new ShiftRow
			{
				Id        = 1,
				Plain     = new DateTime(2026, 5, 4, 22, 10, 11, 123),
				Typed     = new DateTime(2026, 5, 4, 22, 10, 11, 123),
				Day       = new DateTime(2026, 5, 4),
				Converted = new DateTime(2026, 5, 4, 22, 10, 11),
				Start     = start,
				End       = start + Span,
			};
		}

		static bool IsNullable(ShiftDuration duration) => duration is ShiftDuration.CapturedNullable or ShiftDuration.InlinedNullable;

		static bool IsInlined(ShiftDuration duration) => duration is ShiftDuration.Inlined or ShiftDuration.InlinedNullable;

		static bool IsFilter(ShiftShape shape) => shape is ShiftShape.FilterEqual or ShiftShape.FilterGreaterOrEqual;

		enum Outcome
		{
			Value,
			Refused,
			NotCompared,
		}

		// What a cell answers where the server does not add: the sum of a projection is left to the client, a filter
		// is refused. In the row of a set, and under Sql.ToSql, the duration the client adds is read back from the
		// server first, and how a provider returns a TimeSpan of more than a day is not what this fixture is about.
		static Outcome GetOutcome(string context, ShiftColumn column, ShiftDuration duration, ShiftShape shape)
		{
			var isDifference = duration == ShiftDuration.ColumnDifference;
			var isReadBack   = !isDifference && (shape == ShiftShape.Concat || (IsInlined(duration) && shape == ShiftShape.Projection));

			// What a converter stores is not for the server to add to.
			if (column == ShiftColumn.Converted)
				return IsFilter(shape) ? Outcome.Refused : isReadBack ? Outcome.NotCompared : Outcome.Value;

			if (context.IsAnyOf(TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllNativeAccess))
			{
				if (isDifference && !context.IsAnyOf(TestProvName.AllNativeAccess))
					return Outcome.Refused;

				return IsFilter(shape) ? Outcome.Refused : isReadBack ? Outcome.NotCompared : Outcome.Value;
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
					Assert.That(() => cell(), Throws.TypeOf<LinqToDBException>());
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
			using var t  = db.CreateLocalTable([CreateRow()]);

			var stored  = t.Single();
			var outcome = GetOutcome(context, column, duration, shape);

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

			switch (shape)
			{
				case ShiftShape.Projection:
				{
					t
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
					t
						.Select(selector)
						.Concat(t.Select(selector))
						.ToList()
						.ShouldBe(new List<T> { expected, expected });

					break;
				}
			}
		}

		[Test]
		public void DifferenceUnderDistinct([DataSources(false)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([CreateRow()]);

			var stored = t.Single();

			// Where the server does not subtract, the difference is a value of the client over columns the row does
			// not hold, which Distinct() refuses.
			var isRefused = context.IsAnyOf(TestProvName.AllNativeAccess, TestProvName.AllInformix);

			Run(isRefused ? Outcome.Refused : Outcome.Value, () => t
				.Select(r => r.End - r.Start)
				.Distinct()
				.ToList()
				.ShouldBe([stored.End - stored.Start]));

			// DB2 and SAP HANA subtract, and have nothing to add the difference with.
			Run(isRefused || context.IsAnyOf(TestProvName.AllDB2, TestProvName.AllSapHana) ? Outcome.Refused : Outcome.Value, () => t
				.Select(r => r.Plain + (r.End - r.Start))
				.Distinct()
				.ToList()
				.ShouldBe([stored.Plain + (stored.End - stored.Start)]));
		}

		[Test]
		public void CompiledShift(
			[DataSources(false)] string      context,
			[Values]             ShiftColumn column,
			[Values]             bool        isNullable,
			[Values]             bool        isFilter)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([CreateRow()]);

			var stored  = t.Single();
			var sum     = GetValue(stored, column) + Span;
			var outcome = GetOutcome(context, column, ShiftDuration.Captured, isFilter ? ShiftShape.FilterEqual : ShiftShape.Projection);

			if (isNullable)
				Run(outcome, () => CheckCompiled<TimeSpan?, DateTime?>(db, column, isFilter, Span, sum));
			else
				Run(outcome, () => CheckCompiled<TimeSpan, DateTime>(db, column, isFilter, Span, sum));
		}

		static void CheckCompiled<TDuration, T>(IDataContext db, ShiftColumn column, bool isFilter, TDuration duration, T expected)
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
			}
			else
			{
				var selector = Expression.Lambda<Func<ShiftRow, T>>(shifted, row);
				var selected = Expression.Call(typeof(Queryable), nameof(Queryable.Select), [typeof(ShiftRow), typeof(T)], table, Expression.Quote(selector));
				var query    = CompiledQuery.Compile(Expression.Lambda<Func<IDataContext, TDuration, IQueryable<T>>>(selected, context, parameter));

				query(db, duration)
					.Single()
					.ShouldBe(expected);
			}
		}
	}
}
