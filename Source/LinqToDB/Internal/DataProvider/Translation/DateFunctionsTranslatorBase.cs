using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.DataProvider.Translation
{
	public abstract class DateFunctionsTranslatorBase : MemberTranslatorBase
	{
		protected DateFunctionsTranslatorBase()
		{
			RegisterDateTime();
			RegisterDateTimeOffset();
			RegisterTimeSpan();

#if SUPPORTS_DATEONLY
			RegisterDateOnly();
#endif

			Registration.RegisterMethod((int? year, int? month, int? day) => Sql.MakeDateTime(year, month, day), TranslateMakeDateTime);
			Registration.RegisterMethod((int year, int month, int day, int hour, int minute, int second) => Sql.MakeDateTime(year, month, day, hour, minute, second), TranslateMakeDateTime);
		}

		void RegisterDateTime()
		{
			Registration.RegisterConstructor((int year, int month, int day) 
				=> new DateTime(year, month, day), TranslateDateTimeConstructor);
			Registration.RegisterConstructor((int year, int month, int day, int hour, int minute, int second) 
				=> new DateTime(year, month, day, hour, minute, second), TranslateDateTimeConstructor);
			Registration.RegisterConstructor((int year, int month, int day, int hour, int minute, int second, int millisecond) 
				=> new DateTime(year, month, day, hour, minute, second, millisecond), TranslateDateTimeConstructor);

			Registration.RegisterMethod((int year, int month, int day, int hour, int minute, int second)
				=> Sql.MakeDateTime(year, month, day, hour, minute, second), TranslateMakeDateTimeMethod);

			Registration.RegisterMember((DateTime dt) => dt.Year,        (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.Year));
			Registration.RegisterMember((DateTime dt) => dt.Month,       (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.Month));
			Registration.RegisterMember((DateTime dt) => dt.Day,         (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.Day));
			Registration.RegisterMember((DateTime dt) => dt.Hour,        (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.Hour));
			Registration.RegisterMember((DateTime dt) => dt.Minute,      (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.Minute));
			Registration.RegisterMember((DateTime dt) => dt.Second,      (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.Second));
			Registration.RegisterMember((DateTime dt) => dt.Millisecond, (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.Millisecond));
			Registration.RegisterMember((DateTime dt) => dt.DayOfYear,   (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.DayOfYear));
			Registration.RegisterMember((DateTime dt) => dt.DayOfWeek,   (tc, me, tf) => TranslateDateTimeMember(tc, me, tf, Sql.DateParts.WeekDay));
			Registration.RegisterMember((DateTime dt) => dt.Date, TranslateDateTimeTruncationToDate);

			Registration.RegisterMember((DateTime dt) => dt.TimeOfDay, TranslateDateTimeTruncationToTime);

			Registration.RegisterMethod((DateTime dt) => Sql.DateAdd(Sql.DateParts.Year, 0, dt), TranslateDateTimeDateAdd);

			Registration.RegisterMethod((DateTime dt) => dt.AddYears(0),        (tc, mc, tf) => TranslateDateTimeAddMember(tc, mc, tf, Sql.DateParts.Year));
			Registration.RegisterMethod((DateTime dt) => dt.AddMonths(0),       (tc, mc, tf) => TranslateDateTimeAddMember(tc, mc, tf, Sql.DateParts.Month));
			Registration.RegisterMethod((DateTime dt) => dt.AddDays(0),         (tc, mc, tf) => TranslateDateTimeAddMember(tc, mc, tf, Sql.DateParts.Day));
			Registration.RegisterMethod((DateTime dt) => dt.AddHours(0),        (tc, mc, tf) => TranslateDateTimeAddMember(tc, mc, tf, Sql.DateParts.Hour));
			Registration.RegisterMethod((DateTime dt) => dt.AddMinutes(0),      (tc, mc, tf) => TranslateDateTimeAddMember(tc, mc, tf, Sql.DateParts.Minute));
			Registration.RegisterMethod((DateTime dt) => dt.AddSeconds(0),      (tc, mc, tf) => TranslateDateTimeAddMember(tc, mc, tf, Sql.DateParts.Second));
			Registration.RegisterMethod((DateTime dt) => dt.AddMilliseconds(0), (tc, mc, tf) => TranslateDateTimeAddMember(tc, mc, tf, Sql.DateParts.Millisecond));

			Registration.RegisterMethod((DateTime dt) => Sql.DatePart(Sql.DateParts.Year, dt), TranslateDateTimeSqlDatepart);

			Registration.RegisterMethod(() => Sql.GetDate(),           TranslateSqlGetDate);
			Registration.RegisterMember(() => Sql.CurrentTimestamp,    TranslateServerNow);
			Registration.RegisterMember(() => Sql.CurrentTimestamp2,   TranslateServerNow);
			Registration.RegisterMember(() => DateTime.Now,            TranslateNow);
			Registration.RegisterMember(() => DateTime.UtcNow,         TranslateUtcNow);
			Registration.RegisterMember(() => Sql.CurrentTimestampUtc, TranslateUtcNow);
		}

		void RegisterDateTimeOffset()
		{
			Registration.RegisterMember(() => DateTimeOffset.Now,      TranslateZonedNow);
			Registration.RegisterMember(() => DateTimeOffset.UtcNow,   TranslateZonedUtcNow);

			Registration.RegisterMember((DateTimeOffset dt) => dt.Year, (tc,        me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.Year));
			Registration.RegisterMember((DateTimeOffset dt) => dt.Month, (tc,       me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.Month));
			Registration.RegisterMember((DateTimeOffset dt) => dt.Day, (tc,         me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.Day));
			Registration.RegisterMember((DateTimeOffset dt) => dt.Hour, (tc,        me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.Hour));
			Registration.RegisterMember((DateTimeOffset dt) => dt.Minute, (tc,      me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.Minute));
			Registration.RegisterMember((DateTimeOffset dt) => dt.Second, (tc,      me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.Second));
			Registration.RegisterMember((DateTimeOffset dt) => dt.Millisecond, (tc, me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.Millisecond));
			Registration.RegisterMember((DateTimeOffset dt) => dt.DayOfYear, (tc,   me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.DayOfYear));
			Registration.RegisterMember((DateTimeOffset dt) => dt.DayOfWeek, (tc,   me, tf) => TranslateDateTimeOffsetMember(tc, me, tf, Sql.DateParts.WeekDay));
			Registration.RegisterMember((DateTimeOffset dt) => dt.Date, TranslateDateTimeOffsetTruncationToDate);

			Registration.RegisterMember((DateTimeOffset dt) => dt.DateTime,    TranslateDateTimeOffsetDateTime);
			Registration.RegisterMember((DateTimeOffset dt) => dt.UtcDateTime, TranslateDateTimeOffsetUtcDateTime);

			Registration.RegisterMethod((DateTimeOffset dt) => dt.ToUniversalTime(),          TranslateDateTimeOffsetToUniversalTime);
			Registration.RegisterMethod((DateTimeOffset dt) => dt.ToOffset(default), TranslateDateTimeOffsetToOffset);

			Registration.RegisterConstructor((DateTime dateTime, TimeSpan offset)
				=> new DateTimeOffset(dateTime, offset), TranslateDateTimeOffsetConstructor);

			Registration.RegisterMember((DateTimeOffset dt) => dt.Offset, TranslateDateTimeOffsetOffset);

#if NET8_0_OR_GREATER
			// TotalOffsetMinutes is not on the portable target frameworks, so there is nothing to translate there.
			Registration.RegisterMember((DateTimeOffset dt) => dt.TotalOffsetMinutes, TranslateDateTimeOffsetTotalOffsetMinutes);
#endif

			Registration.RegisterMember((DateTimeOffset dt) => dt.TimeOfDay, TranslateDateTimeOffsetTruncationToTime);

			Registration.RegisterMethod((DateTimeOffset dt) => Sql.DateAdd(Sql.DateParts.Year, 0, dt), TranslateDateTimeOffsetDateAdd);

			Registration.RegisterMethod((DateTimeOffset dt) => dt.AddYears(0), (tc,        mc, tf) => TranslateDateTimeOffsetAddMember(tc, mc, tf, Sql.DateParts.Year));
			Registration.RegisterMethod((DateTimeOffset dt) => dt.AddMonths(0), (tc,       mc, tf) => TranslateDateTimeOffsetAddMember(tc, mc, tf, Sql.DateParts.Month));
			Registration.RegisterMethod((DateTimeOffset dt) => dt.AddDays(0), (tc,         mc, tf) => TranslateDateTimeOffsetAddMember(tc, mc, tf, Sql.DateParts.Day));
			Registration.RegisterMethod((DateTimeOffset dt) => dt.AddHours(0), (tc,        mc, tf) => TranslateDateTimeOffsetAddMember(tc, mc, tf, Sql.DateParts.Hour));
			Registration.RegisterMethod((DateTimeOffset dt) => dt.AddMinutes(0), (tc,      mc, tf) => TranslateDateTimeOffsetAddMember(tc, mc, tf, Sql.DateParts.Minute));
			Registration.RegisterMethod((DateTimeOffset dt) => dt.AddSeconds(0), (tc,      mc, tf) => TranslateDateTimeOffsetAddMember(tc, mc, tf, Sql.DateParts.Second));
			Registration.RegisterMethod((DateTimeOffset dt) => dt.AddMilliseconds(0), (tc, mc, tf) => TranslateDateTimeOffsetAddMember(tc, mc, tf, Sql.DateParts.Millisecond));

			Registration.RegisterMethod((DateTimeOffset dt) => Sql.DatePart(Sql.DateParts.Year, dt), TranslateDateTimeOffsetSqlDatepart);

			Registration.RegisterMethod((DateTimeOffset dt, string tz) => Sql.AtTimeZone(dt, tz), TranslateAtTimeZone);
			Registration.RegisterMethod((DateTime dt,       string tz) => Sql.AtTimeZone(dt, tz), TranslateAtTimeZone);

			// The BCL spelling of the same conversion, and the one the Npgsql EF Core provider translates. Only the
			// DateTimeOffset overload: its source zone is the offset the value carries, so nothing is inferred from
			// DateTimeKind - which is what rules the DateTime overloads out.
			Registration.RegisterMethod((DateTimeOffset dt, string tz) => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(dt, tz), TranslateAtTimeZone);
		}

		/// <summary>
		/// Builds the node for <see cref="Sql.AtTimeZone(DateTimeOffset?, string)"/> and its <see cref="DateTime"/>
		/// overload. The kind follows from the operand's declared type, which is what makes the two overloads one
		/// handler.
		/// </summary>
		Expression? TranslateAtTimeZone(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			// The operand's declared type picks the direction: an instant is re-expressed in the zone, a wall clock
			// is read as being in it. Written against the underlying type so the nullable and non-nullable spellings
			// - Sql.AtTimeZone takes DateTimeOffset?, TimeZoneInfo takes DateTimeOffset - share one handler.
			var operandType = methodCall.Method.GetParameters()[0].ParameterType;
			operandType = Nullable.GetUnderlyingType(operandType) ?? operandType;

			var kind = operandType == typeof(DateTimeOffset)
				? SqlTimeZoneConversionKind.ConvertZone
				: SqlTimeZoneConversionKind.AttachZone;

			// Asked before the node is built. Sql.AtTimeZone has no .NET answer, so it is refused by name wherever it
			// appears; the BCL spelling declines quietly outside SQL so a projection still answers in .NET.
			var canLower = translationContext.ProviderFlags.CanLowerTimeZoneConversion(kind);
			var quiet    = methodCall.Method.DeclaringType != typeof(Sql) && !translationFlags.HasFlag(TranslationFlags.Sql);

			if (!canLower && !translationContext.ProviderFlags.CanLowerTimeZoneConversion(SqlTimeZoneConversionKind.ToWallTime))
				return quiet ? null : translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_TimeZone_Conversion);

			// The comparison's column must not type the arguments: it would convert a captured DateTime through a
			// DateTimeOffset column's mapping.
			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0], out var value, out var valueError))
				return quiet ? null : valueError;

			// Applied to a value without an offset, AT TIME ZONE attaches the zone instead of converting to it, and no
			// component can be read from it either - so this is named before the advice to read one.
			if (kind == SqlTimeZoneConversionKind.ConvertZone && !CarriesOffset(translationContext, value))
				return quiet ? null : translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_TimeZone_OffsetlessValue);

			// "Read a component instead" is advice only where a wall clock can be read.
			if (!canLower)
				return quiet ? null : translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_TimeZone_ZonedResult);

			if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[1], out var zone, out var zoneError))
				return quiet ? null : zoneError;

			var factory    = translationContext.ExpressionFactory;
			var conversion = new SqlTimeZoneConversionExpression(value, ZoneOperand(translationContext, zone), kind, factory.GetDbDataType(typeof(DateTimeOffset)));

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, conversion, methodCall);
		}

#if SUPPORTS_DATEONLY
		void RegisterDateOnly()
		{
			Registration.RegisterMethod((int year, int month, int day) => Sql.MakeDateOnly(year, month, day), TranslateMakeDateOnlyMethod);

			Registration.RegisterConstructor((int year, int month, int day) => new DateOnly(year, month, day), TranslateDateOnlyConstructor);
			Registration.RegisterMember((DateOnly dt) => dt.Year, (tc,      me, tf) => TranslateDateOnlyMember(tc, me, tf, Sql.DateParts.Year));
			Registration.RegisterMember((DateOnly dt) => dt.Month, (tc,     me, tf) => TranslateDateOnlyMember(tc, me, tf, Sql.DateParts.Month));
			Registration.RegisterMember((DateOnly dt) => dt.Day, (tc,       me, tf) => TranslateDateOnlyMember(tc, me, tf, Sql.DateParts.Day));
			Registration.RegisterMember((DateOnly dt) => dt.DayOfYear, (tc, me, tf) => TranslateDateOnlyMember(tc, me, tf, Sql.DateParts.DayOfYear));
			Registration.RegisterMember((DateOnly dt) => dt.DayOfWeek, (tc, me, tf) => TranslateDateOnlyMember(tc, me, tf, Sql.DateParts.WeekDay));

			Registration.RegisterMethod((DateOnly dt) => Sql.DateAdd(Sql.DateParts.Year, 0, dt), TranslateDateOnlyDateAdd);

			Registration.RegisterMethod((DateOnly dt) => dt.AddYears(0), (tc,  mc, tf) => TranslateDateOnlyAddMember(tc, mc, tf, Sql.DateParts.Year));
			Registration.RegisterMethod((DateOnly dt) => dt.AddMonths(0), (tc, mc, tf) => TranslateDateOnlyAddMember(tc, mc, tf, Sql.DateParts.Month));
			Registration.RegisterMethod((DateOnly dt) => dt.AddDays(0), (tc,   mc, tf) => TranslateDateOnlyAddMember(tc, mc, tf, Sql.DateParts.Day));

			Registration.RegisterMethod((DateOnly dt) => Sql.DatePart(Sql.DateParts.Year, dt), TranslateDateOnlySqlDatepart);
		}
#endif

		Expression? TranslateDateTimeConstructor(ITranslationContext translationContext, Expression expression, TranslationFlags translationFlags)
		{
			if (expression is not NewExpression newExpression)
				return null;

			if (newExpression.Arguments.Count < 3)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(newExpression.Arguments[0], out var year)  ||
				!translationContext.TranslateToSqlExpression(newExpression.Arguments[1], out var month) ||
				!translationContext.TranslateToSqlExpression(newExpression.Arguments[2], out var day))
			{
				return null;
			}

			ISqlExpression? hour        = null;
			ISqlExpression? minute      = null;
			ISqlExpression? second      = null;
			ISqlExpression? millisecond = null;

			if (newExpression.Arguments.Count > 3)
			{
				if (!translationContext.TranslateToSqlExpression(newExpression.Arguments[3], out hour)   ||
				    !translationContext.TranslateToSqlExpression(newExpression.Arguments[4], out minute) ||
				    !translationContext.TranslateToSqlExpression(newExpression.Arguments[5], out second))
				{
					return null;
				}
			}

			if (newExpression.Arguments.Count > 6)
			{
				if (!translationContext.TranslateToSqlExpression(newExpression.Arguments[6], out millisecond))
					return null;
			}

			var makeExpression = TranslateMakeDateTime(translationContext, translationContext.ExpressionFactory.GetDbDataType(expression.Type), year, month, day, hour, minute, second, millisecond);

			if (makeExpression == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, makeExpression, newExpression);
		}

		Expression? TranslateMakeDateTimeMethod(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (methodCall.Arguments.Count < 6)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0].UnwrapConvert(), out var year)   ||
				!translationContext.TranslateToSqlExpression(methodCall.Arguments[1].UnwrapConvert(), out var month)  ||
				!translationContext.TranslateToSqlExpression(methodCall.Arguments[2].UnwrapConvert(), out var day)    ||
				!translationContext.TranslateToSqlExpression(methodCall.Arguments[3].UnwrapConvert(), out var hour)   ||
				!translationContext.TranslateToSqlExpression(methodCall.Arguments[4].UnwrapConvert(), out var minute) ||
				!translationContext.TranslateToSqlExpression(methodCall.Arguments[5].UnwrapConvert(), out var second))
			{
				return null;
			}

			var makeExpression = TranslateMakeDateTime(translationContext, translationContext.ExpressionFactory.GetDbDataType(methodCall.Type), year, month, day, hour, minute, second, null);

			if (makeExpression == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, makeExpression, methodCall);
		}

		Expression? TranslateMakeDateTime(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (methodCall.Arguments.Count < 3)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0].UnwrapConvert(), out var year)  ||
			    !translationContext.TranslateToSqlExpression(methodCall.Arguments[1].UnwrapConvert(), out var month) ||
			    !translationContext.TranslateToSqlExpression(methodCall.Arguments[2].UnwrapConvert(), out var day))
			{
				return null;
			}

			ISqlExpression? hour   = null;
			ISqlExpression? minute = null;
			ISqlExpression? second = null;

			if (methodCall.Arguments.Count > 3)
			{
				if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[3].UnwrapConvert(), out hour)   ||
				    !translationContext.TranslateToSqlExpression(methodCall.Arguments[4].UnwrapConvert(), out minute) ||
				    !translationContext.TranslateToSqlExpression(methodCall.Arguments[5].UnwrapConvert(), out second))
				{
					return null;
				}
			}

			var makeExpression = TranslateMakeDateTime(translationContext, translationContext.ExpressionFactory.GetDbDataType(methodCall.Type.UnwrapNullableType()), year, month, day, hour, minute, second, null);

			if (makeExpression == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, makeExpression, methodCall);
		}

		Expression? TranslateSqlGetDate(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var translated = TranslateServerNow(translationContext, translationFlags);
			if (translated == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, translated, methodCall);
		}

		void RegisterTimeSpan()
		{
			// A Component truncates toward zero within the unit named last - stated rather than implied, because
			// the same unit reads differently depending on what encloses it. Total* keeps the whole interval and
			// its fraction and has nothing enclosing it, Ticks among them: it is a Total, not a Component.
			Registration.RegisterMember((TimeSpan ts) => ts.Days,              (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Day,         SqlIntervalPartKind.Component, null));
			Registration.RegisterMember((TimeSpan ts) => ts.Hours,             (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Hour,        SqlIntervalPartKind.Component, SqlIntervalUnit.Day));
			Registration.RegisterMember((TimeSpan ts) => ts.Minutes,           (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Minute,      SqlIntervalPartKind.Component, SqlIntervalUnit.Hour));
			Registration.RegisterMember((TimeSpan ts) => ts.Seconds,           (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Second,      SqlIntervalPartKind.Component, SqlIntervalUnit.Minute));
			Registration.RegisterMember((TimeSpan ts) => ts.Milliseconds,      (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Millisecond, SqlIntervalPartKind.Component, SqlIntervalUnit.Second));

			Registration.RegisterMember((TimeSpan ts) => ts.Ticks,             (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Tick,        SqlIntervalPartKind.Total,     null));
			Registration.RegisterMember((TimeSpan ts) => ts.TotalDays,         (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Day,         SqlIntervalPartKind.Total,     null));
			Registration.RegisterMember((TimeSpan ts) => ts.TotalHours,        (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Hour,        SqlIntervalPartKind.Total,     null));
			Registration.RegisterMember((TimeSpan ts) => ts.TotalMinutes,      (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Minute,      SqlIntervalPartKind.Total,     null));
			Registration.RegisterMember((TimeSpan ts) => ts.TotalSeconds,      (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Second,      SqlIntervalPartKind.Total,     null));
			Registration.RegisterMember((TimeSpan ts) => ts.TotalMilliseconds, (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Millisecond, SqlIntervalPartKind.Total,     null));

#if NET8_0_OR_GREATER
			Registration.RegisterMember((TimeSpan ts) => ts.Microseconds,      (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Microsecond, SqlIntervalPartKind.Component, SqlIntervalUnit.Millisecond));
			Registration.RegisterMember((TimeSpan ts) => ts.Nanoseconds,       (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Nanosecond,  SqlIntervalPartKind.Component, SqlIntervalUnit.Microsecond));
			Registration.RegisterMember((TimeSpan ts) => ts.TotalMicroseconds, (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Microsecond, SqlIntervalPartKind.Total,     null));
			Registration.RegisterMember((TimeSpan ts) => ts.TotalNanoseconds,  (tc, me, tf) => TranslateTimeSpanMember(tc, me, tf, SqlIntervalUnit.Nanosecond,  SqlIntervalPartKind.Total,     null));
#endif

			Registration.RegisterUnaryInternal(ExpressionType.Negate, typeof(TimeSpan),  TranslateTimeSpanNegate);
			Registration.RegisterUnaryInternal(ExpressionType.Negate, typeof(TimeSpan?), TranslateTimeSpanNegate);

			// Comparisons need a handler of their own: without one the two sides are compared as the numbers they
			// are stored as, which is only right when both were declared in the same unit.
			foreach (var comparison in new[]
			{
				ExpressionType.Equal, ExpressionType.NotEqual,
				ExpressionType.GreaterThan, ExpressionType.GreaterThanOrEqual,
				ExpressionType.LessThan, ExpressionType.LessThanOrEqual,
			})
			{
				Registration.RegisterBinaryInternal(comparison, typeof(TimeSpan),  typeof(TimeSpan),  TranslateIntervalComparison);
				Registration.RegisterBinaryInternal(comparison, typeof(TimeSpan?), typeof(TimeSpan?), TranslateIntervalComparison);
			}

			// Adding or subtracting two durations needs a handler for the reason the comparisons above give: without
			// one the two stored numbers are combined as they stand, which is only right when both were declared in
			// the same unit.
			foreach (var interval in new[] { typeof(TimeSpan), typeof(TimeSpan?) })
			{
				Registration.RegisterBinaryInternal(ExpressionType.Add,      interval, interval, TranslateIntervalArithmetic);
				Registration.RegisterBinaryInternal(ExpressionType.Subtract, interval, interval, TranslateIntervalArithmetic);

				// A ratio needs a handler of its own for two reasons the sum does not have: it answers a number
				// rather than a duration, and the division is a floating one - so even two durations declared in the
				// same unit, whose stored numbers are already commensurable, divide wrongly when the provider does
				// what their integral storage asks and truncates.
				Registration.RegisterBinaryInternal(ExpressionType.Divide, interval, interval, TranslateIntervalRatio);
			}

			Registration.RegisterBinaryInternal(ExpressionType.Subtract, typeof(DateTime),        typeof(DateTime),        TranslateDateTimeDifference);
			Registration.RegisterBinaryInternal(ExpressionType.Subtract, typeof(DateTime?),       typeof(DateTime?),       TranslateDateTimeDifference);
			Registration.RegisterBinaryInternal(ExpressionType.Subtract, typeof(DateTimeOffset),  typeof(DateTimeOffset),  TranslateDateTimeDifference);
			Registration.RegisterBinaryInternal(ExpressionType.Subtract, typeof(DateTimeOffset?), typeof(DateTimeOffset?), TranslateDateTimeDifference);

			foreach (var temporal in new[] { typeof(DateTime), typeof(DateTime?), typeof(DateTimeOffset), typeof(DateTimeOffset?) })
			{
				foreach (var interval in new[] { typeof(TimeSpan), typeof(TimeSpan?) })
				{
					Registration.RegisterBinaryInternal(ExpressionType.Add,      temporal, interval, TranslateTemporalArithmetic);
					Registration.RegisterBinaryInternal(ExpressionType.Subtract, temporal, interval, TranslateTemporalArithmetic);
				}
			}
		}

		/// <summary>
		/// Adds or subtracts two durations, bringing them to a common unit first.
		/// </summary>
		/// <remarks>
		/// A duration lowers to the number it is stored as, and the unit that number is in lives in the column
		/// descriptor rather than in the expression. Two durations declared in different units therefore arrive here
		/// as plain numbers that are not commensurable - ninety minutes held as 1800 seconds and as 18000000000 ticks
		/// - and combining them as they stand answers with the sum of two unrelated counts, read back through
		/// whichever descriptor the walk reaches first.
		/// <para>
		/// Both sides are taken to ticks instead, which is the representation every duration shares and the one a
		/// computed difference already carries. The result is marked as a tick count rather than left bare, so the
		/// reader builds a <see cref="TimeSpan"/> from it through the constructor rather than looking for a column
		/// descriptor that a computed value does not have.
		/// </para>
		/// <para>
		/// Operands already agreeing on a unit are left to the generic binary handling. Their stored numbers are
		/// commensurable as they are, and taking them to ticks would put a multiplication on the column and lose
		/// whatever index it has - the same reason the comparison path converts the other side rather than the
		/// column when it can.
		/// </para>
		/// </remarks>
		Expression? TranslateIntervalArithmetic(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
		{
			// Dropped for the reason the comparison gives: what this sends is a tick count, and the column the
			// result is assigned to has nothing to say about how one is written.
			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var left  = TranslateIntervalOperand(translationContext, binaryExpression.Left,  translationFlags);
			var right = TranslateIntervalOperand(translationContext, binaryExpression.Right, translationFlags);

			if (left == null && right == null)
				return null;

			var leftUnit  = left  == null ? null : IntervalResolutionOf(left);
			var rightUnit = right == null ? null : IntervalResolutionOf(right);

			// An interval whose unit cannot be read is not something to reconcile against anything.
			if (left != null && leftUnit == null || right != null && rightUnit == null)
				return null;

			// Both sides declared and already counting in the same unit: their stored numbers are commensurable as
			// they stand, so the generic handling adds them without putting arithmetic on either column.
			if (left != null && right != null && leftUnit == rightUnit)
				return null;

			// One side is an ordinary TimeSpan rather than a stored duration, and what happens to it depends on what
			// it is beside. Against a declared column the generic handling already writes it through that column's
			// converter - the value goes into the column's unit and the column stays bare, which is both right and
			// the cheaper shape - so that pairing is left alone.
			//
			// Against a computed difference there is no column and no converter to be written through, and the value
			// reaches the statement as whatever the provider maps a bare TimeSpan to, beside a tick count. Providers
			// that cannot compare the two say so - SQL Server calls it an operand type clash - which is loud rather
			// than wrong, but the query is an ordinary one and it should answer. So the value is counted in ticks
			// here, the way the comparison path counts one.
			if (left == null || right == null)
			{
				// A stored duration that never declared its unit is a different case again, and the only one of the
				// three with nothing to work with. Its number counts whatever a hand-written converter decided, and
				// nothing in the model says what - so it cannot be brought onto the other side's terms, and adding
				// the two raw numbers is a wrong duration rather than a refused one. Refused by name, which also
				// leaves a projection free to answer it in .NET, where both sides are real durations again.
				var undeclared = left == null ? binaryExpression.Left : binaryExpression.Right;

				if (IsUndeclaredStorage(translationContext, undeclared, translationFlags))
					return translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_UndeclaredOperand);

				var declared = left ?? right!;

				// A tick count a translator computed - an offset, an earlier sum - has no column converter either.
				if (declared is SqlIntervalExpression { Value: var stored } && QueryHelper.GetColumnDescriptor(stored) != null)
					return null;
			}

			// The reconciled value is a tick count, and it has to come back as one: nothing turns a fractional number
			// into a TimeSpan, so a storage that cannot hold a tick count as a whole number leaves the arithmetic
			// right and the read impossible. Access is the case - it has no 64-bit integer, so a duration is kept as
			// money there and the sum arrives as a decimal the reader cannot make a duration of.
			//
			// Refused by name rather than left to the generic handling, which is what produced the wrong answer this
			// exists to stop. It joins the tick-count refusals that provider already declares for every other path.
			if (left != null && !CarriesWholeTicks(left) || right != null && !CarriesWholeTicks(right))
				return translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_Operation);

			var factory  = translationContext.ExpressionFactory;
			var tickType = factory.GetDbDataType(typeof(long));

			var leftTicks = left != null
				? new SqlIntervalPartExpression(left, SqlIntervalUnit.Tick, SqlIntervalPartKind.Total, tickType)
				: ValueIn(translationContext, binaryExpression.Left, translationFlags, 1, roundUp: false);

			var rightTicks = right != null
				? new SqlIntervalPartExpression(right, SqlIntervalUnit.Tick, SqlIntervalPartKind.Total, tickType)
				: ValueIn(translationContext, binaryExpression.Right, translationFlags, 1, roundUp: false);

			if (leftTicks == null || rightTicks == null)
				return null;

			var combined = binaryExpression.NodeType == ExpressionType.Add
				? factory.Add(tickType, leftTicks, rightTicks)
				: factory.Sub(tickType, leftTicks, rightTicks);

			// Pinned to the tick type rather than left to whatever the provider's own arithmetic produces. Adding two
			// integers is not integer addition everywhere - Firebird answers a wider integer than it was given and
			// Informix a decimal - and the only thing that turns the result back into a TimeSpan is a whole tick
			// count, so the type has to be stated rather than assumed.
			combined = factory.Cast(combined, tickType, true);

			var resultType = factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Int64);

			return translationContext.CreatePlaceholder(
				translationContext.CurrentSelectQuery,
				new SqlIntervalExpression(combined, resultType, SqlIntervalType.ClrTimeSpan),
				binaryExpression);
		}

		/// <summary>
		/// Divides one duration by another, which asks how many of the second fit in the first.
		/// </summary>
		/// <remarks>
		/// Kept apart from <see cref="TranslateIntervalArithmetic"/> because the answer is not a duration: a ratio is
		/// dimensionless, so it comes back as a bare number and cannot be marked as a tick count the way a sum is.
		/// <para>
		/// Both sides are taken to ticks and the ratio formed there, and the division is a floating one on both
		/// counts. Two durations declared in the same unit are <em>not</em> left to the generic handling, which is
		/// where this differs from the sum: their stored numbers are commensurable, but they are also integral, so a
		/// provider divides them as integers - fifteen minutes over thirty answered zero rather than one half.
		/// </para>
		/// <para>
		/// An ordinary value on either side is left alone. The generic handling writes it through the other operand's
		/// column descriptor, which puts it in that column's unit, so the two numbers already count the same thing.
		/// </para>
		/// </remarks>
		Expression? TranslateIntervalRatio(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
		{
			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var left  = TranslateIntervalOperand(translationContext, binaryExpression.Left,  translationFlags);
			var right = TranslateIntervalOperand(translationContext, binaryExpression.Right, translationFlags);

			if (left == null || right == null)
				return null;

			if (IntervalResolutionOf(left) == null || IntervalResolutionOf(right) == null)
				return null;

			// The same limit the sum has: a tick count that cannot be held as a whole number is one the reader cannot
			// turn back into anything, and here it would also be a ratio taken of a rounded value.
			if (!CarriesWholeTicks(left) || !CarriesWholeTicks(right))
				return translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_Operation);

			var factory    = translationContext.ExpressionFactory;
			var tickType   = factory.GetDbDataType(typeof(long));
			var ratioType  = factory.GetDbDataType(binaryExpression.Type);

			var leftTicks  = new SqlIntervalPartExpression(left,  SqlIntervalUnit.Tick, SqlIntervalPartKind.Total, tickType);
			var rightTicks = new SqlIntervalPartExpression(right, SqlIntervalUnit.Tick, SqlIntervalPartKind.Total, tickType);

			var ratio = factory.Div(
				ratioType,
				factory.Cast(leftTicks,  ratioType, true),
				factory.Cast(rightTicks, ratioType, true));

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, ratio, binaryExpression);
		}

		/// <summary>
		/// Whether an operand is a stored value that carries no declared unit.
		/// </summary>
		/// <remarks>
		/// The question separates the two things that reach here having failed to become an interval. A literal or a
		/// parameter is a real <see cref="TimeSpan"/> and can be counted into any unit asked of it. A column mapped
		/// through a hand-written value converter cannot: what is stored is a number the converter chose, and only a
		/// <see cref="LinqToDB.Mapping.DurationAttribute"/> would say what it counts.
		/// </remarks>
		static bool IsUndeclaredStorage(ITranslationContext translationContext, Expression operand, TranslationFlags translationFlags)
		{
			if (translationContext.Translate(operand, translationFlags) is not SqlPlaceholderExpression placeholder)
				return false;

			return QueryHelper.GetColumnDescriptor(placeholder.Sql) is { DurationUnit: null, ValueConverter: not null };
		}

		/// <summary>
		/// Whether an operand's storage can hold a tick count as a whole number.
		/// </summary>
		/// <remarks>
		/// A computed difference is a tick count already and needs nothing. A declared duration is whatever its
		/// column is, and only an integral column can carry the reconciled result back - a duration kept as money,
		/// which is how a provider without a 64-bit integer keeps one, produces a decimal that no conversion turns
		/// into a <see cref="TimeSpan"/>.
		/// </remarks>
		static bool CarriesWholeTicks(ISqlExpression expression)
		{
			if (expression is not SqlIntervalExpression interval)
				return true;

			return interval.Type.DataType is
				DataType.Int64  or DataType.Int32  or DataType.Int16  or DataType.SByte or
				DataType.UInt64 or DataType.UInt32 or DataType.UInt16 or DataType.Byte;
		}

		/// <summary>
		/// The unit an interval operand counts in, whichever of the two interval shapes it is.
		/// </summary>
		static SqlIntervalUnit? IntervalResolutionOf(ISqlExpression expression)
		{
			return expression switch
			{
				SqlIntervalExpression           interval   => interval.IntervalType.Resolution,
				SqlIntervalDifferenceExpression difference => difference.IntervalType.Resolution,
				_                                          => null,
			};
		}

		/// <summary>
		/// Translates <c>date + interval</c> and <c>date - interval</c> into a node that keeps the shift visible.
		/// </summary>
		/// <remarks>
		/// Registered so that it is not left to the generic binary handling, which builds a plain <c>+</c> between
		/// the date and whatever the interval lowered to - a tick count on most providers - and a database
		/// evaluates that without complaint: SQLite reads the date as text, coerces it to a number and answers
		/// with something that still looks like a date. With the shift carried as a node the provider can lower it
		/// properly, and the optimizer can cancel it against the difference it came from.
		/// </remarks>
		Expression? TranslateTemporalArithmetic(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
		{
			// Parameters are taken here, unlike most translations: shifting a fixed date by a computed interval is
			// the ordinary case, and skipping it would hand the expression back to the generic binary handling -
			// which is what produced a raw plus between a date and a tick count.
			//
			// Over a nullable duration the date is lifted, which is no conversion in SQL: the date is translated without
			// it, so that the lifted sum is taken here as the plain one is, before its operands are translated apart.
			var date = binaryExpression.Left is UnaryExpression { NodeType: ExpressionType.Convert } lift && lift.Type.ToUnderlying() == lift.Operand.Type
				? lift.Operand
				: binaryExpression.Left;

			var temporal = TranslateNoRequiredExpression(translationContext, date, translationFlags, skipIfParameter: false);
			if (temporal == null)
				return null;

			// A converter that stores text, a number or a DateOnly leaves the server nothing to add to. A projection reads the
			// column through the converter and adds on the client. One that stores a date or a date with an offset is
			// shifted as the type it stores, and the sum is read and compared through the converter.
			var storedType      = QueryHelper.GetColumnDescriptor(temporal.Sql)?.ValueConverter?.ToProviderExpression.Body.Type.ToUnderlying();
			var isStoredAsOther = storedType != null && storedType != typeof(DateTime) && storedType != typeof(DateTimeOffset);
			var shiftedType     = storedType == null || isStoredAsOther || storedType == binaryExpression.Type.ToUnderlying()
				? binaryExpression.Type
				: binaryExpression.Type.IsNullableType ? storedType.MakeNullable() : storedType;

			// Where the server does not add, Sql.ToSql has no sum to write the duration into. The client holds it, and
			// sent on its own it would come back as the provider returns a time, which need not be what was sent.
			if ((isStoredAsOther || !CanShiftByInterval(translationContext, shiftedType))
				&& !translationContext.CanBeEvaluatedOnClient(binaryExpression.Left)
				&& WithClientDuration(translationContext, binaryExpression) is { } withClientDuration)
			{
				return withClientDuration;
			}

			if (isStoredAsOther)
			{
				return translationFlags.HasFlag(TranslationFlags.Sql)
					? translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_ShiftConverted)
					: null;
			}

			// A date stored by a converter as another type of date, which the provider does not shift, is left to the
			// client the same way.
			if (shiftedType != binaryExpression.Type && !CanShiftByInterval(translationContext, shiftedType))
			{
				return translationFlags.HasFlag(TranslationFlags.Sql)
					? translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_Shift)
					: null;
			}

			if (TranslateClientDifferenceShift(translationContext, binaryExpression, temporal, shiftedType, translationFlags, out var clientShift))
				return clientShift;

			// Without dropping the ambient descriptor the interval is built against the column the whole shift is
			// assigned to, which is a date - and a TimeSpan parameter typed as a DateTime throws outright rather
			// than producing a wrong value.
			SqlPlaceholderExpression? interval;

			using (translationContext.UsingColumnDescriptor(null))
			{
				interval = TranslateNoRequiredExpression(translationContext, binaryExpression.Right, translationFlags, skipIfParameter: false);
			}

			if (interval == null)
				return null;

			// Only a declared duration - or a computed difference, which is one by construction - becomes a shift
			// node, because only then is the amount a number whose unit is known. A TimeSpan the client can evaluate
			// was taken above. Any other one without a declaration is left to the generic binary handling: providers
			// with a native interval type map it to one and add it directly.
			var amount = TryMakeInterval(translationContext, interval.Sql);
			if (amount == null)
			{
				// The row of a set has its operands translated before the sum is asked for again, so a duration the
				// client holds arrives here translated. A provider that shifts dates but not this one is refused by
				// name, as it is for the duration itself. One with no shift at all is refused for a duration the client
				// holds, which it would bind as a time of day and lose the days of; a column keeps its + for the server
				// to judge.
				if (translationFlags.HasFlag(TranslationFlags.Sql)
					&& binaryExpression.Right.Type.ToUnderlying() == typeof(TimeSpan)
					&& (translationContext.ProviderFlags.CanLowerIntervalShift || QueryHelper.UnwrapNullablity(interval.Sql) is SqlParameter or SqlValue)
					&& !CanShiftByInterval(translationContext, shiftedType))
				{
					return translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_Shift);
				}

				return null;
			}

			var factory = translationContext.ExpressionFactory;

			// A declared duration is a number in a unit of its own choosing, so it is asked for its tick total here
			// rather than passed on as it stands. The lowering spends the amount through the provider's own date
			// arithmetic, which has no way to learn that unit - handed 5400 from a column declared in seconds it
			// would spend 5400 ticks, a wrong date rather than a refused one.
			//
			// A difference needs no such step and must not get one: it has no unit of its own, and each provider
			// lowers one into whatever form its own date arithmetic takes - a tick count on most, a native interval
			// on PostgreSQL.
			if (amount is SqlIntervalExpression)
			{
				// A declared duration is a real amount and nothing later removes it, so a provider that cannot spend
				// one says so here rather than building a node the builder will refuse. Refused there it fails the
				// whole query - this was the one interval path that did, while a member and a comparison both
				// degrade to a client-side answer.
				//
				// Asked in this branch only. A shift by a computed difference is built regardless, because
				// start + (end - start) cancels against the difference it came from and asks the provider for
				// nothing at all - declining that here would sink a query that works everywhere today.
				if (!translationContext.ProviderFlags.CanLowerIntervalShift)
					return translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_Shift);

				amount = new SqlIntervalPartExpression(
					amount,
					SqlIntervalUnit.Tick,
					SqlIntervalPartKind.Total,
					factory.GetDbDataType(typeof(long)));
			}

			var shifted = new SqlTemporalArithmeticExpression(
				temporal.Sql,
				amount,
				binaryExpression.NodeType == ExpressionType.Subtract,
				factory.GetDbDataType(shiftedType));

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, shifted, binaryExpression);
		}

		/// <summary>
		/// The sum with a duration the client holds taken out of <c>Sql.ToSql</c>.
		/// </summary>
		/// <returns><see langword="null"/> when there is no such duration under <c>Sql.ToSql</c>.</returns>
		static Expression? WithClientDuration(ITranslationContext translationContext, BinaryExpression binaryExpression)
		{
			var duration = ExpressionHelpers.RemoveToSql(binaryExpression.Right);

			return ReferenceEquals(duration, binaryExpression.Right) || !translationContext.CanBeEvaluatedOnClient(duration)
				? null
				: binaryExpression.Update(binaryExpression.Left, binaryExpression.Conversion, duration);
		}

		/// <summary>
		/// Whether the provider can shift a value of <paramref name="temporalType"/> by an interval.
		/// </summary>
		protected virtual bool CanShiftByInterval(ITranslationContext translationContext, Type temporalType)
		{
			return translationContext.ProviderFlags.CanLowerIntervalShift;
		}

		/// <summary>
		/// Whether the provider shifts a value of <paramref name="temporalType"/> by a <see cref="TimeSpan"/> bound
		/// or written as its own interval type. The shift then carries the duration itself, not its tick count.
		/// </summary>
		protected virtual bool ShiftsByNativeInterval(ITranslationContext translationContext, Type temporalType)
		{
			return false;
		}

		/// <summary>
		/// A date shifted by a <see cref="TimeSpan"/> the client can evaluate: a captured value, a parameter of a
		/// compiled query, or the difference of two client dates.
		/// </summary>
		/// <remarks>
		/// <see cref="MakeDateDifference"/> leaves such a difference to .NET, which has it exactly, so it reaches the
		/// shift as a bare <see cref="TimeSpan"/> parameter, as the other two do. That carries no unit, so the shift
		/// would be left to the generic binary handling: a plain <c>+</c> between a date and a time, which SQL Server
		/// refuses. The client's tick count is passed instead, or the duration itself where
		/// <see cref="ShiftsByNativeInterval"/> says the provider adds one. A shift with
		/// no column in it at all is left to .NET whole. One the provider cannot lower is refused by name, which a
		/// projection answers on the client; a difference is left untranslated there, as it was.
		/// </remarks>
		/// <returns>
		/// <see langword="false"/> when the client cannot evaluate the amount, and the shift is translated as usual;
		/// otherwise <see langword="true"/>, with <paramref name="result"/> <see langword="null"/> where the shift is
		/// left untranslated.
		/// </returns>
		bool TranslateClientDifferenceShift(
			ITranslationContext      translationContext,
			BinaryExpression         binaryExpression,
			SqlPlaceholderExpression temporal,
			Type                     shiftedType,
			TranslationFlags         translationFlags,
			out Expression?          result)
		{
			result = null;

			// Over a nullable date the addition is lifted and the amount converted to TimeSpan?, and between two
			// nullable locals the difference is a TimeSpan? itself; all three spellings are the same shift.
			var amount = binaryExpression.Right;

			// Only a lift is removed: the conversion over a parameter of a compiled query is its type.
			if (amount is UnaryExpression { NodeType: ExpressionType.Convert } lifted && lifted.Type == typeof(TimeSpan?) && lifted.Operand.Type == typeof(TimeSpan))
				amount = lifted.Operand;

			// Sql.ToSql asks for a literal, and the client still holds the value under it.
			var written   = amount;
			amount        = ExpressionHelpers.RemoveToSql(amount);
			var isInlined = !ReferenceEquals(amount, written);

			if (amount.Type.ToUnderlying() != typeof(TimeSpan))
				return false;

			// A duration the client holds is the same amount as such a difference: it has no unit either, and its tick
			// count is known.
			var difference     = amount is BinaryExpression { NodeType: ExpressionType.Subtract } subtraction && AsDateDifference(subtraction) != null ? subtraction : null;
			var isClientAmount = difference != null
				? translationContext.CanBeEvaluatedOnClient(difference.Left) && translationContext.CanBeEvaluatedOnClient(difference.Right)
				: translationContext.CanBeEvaluatedOnClient(amount);

			if (!isClientAmount)
				return false;

			// A literal date shifted by a literal is no shift of a column, and is left as it was written.
			if (isInlined && translationContext.CanBeEvaluatedOnClient(binaryExpression.Left))
				return false;

			if (translationContext.CanBeEvaluatedOnClient(binaryExpression.Left))
				return true;

			// Refused by name where SQL is required, so that it is not left to the generic binary handling: a plain +
			// between a date and a time. Only there, because an error expression refuses everywhere, and a projection
			// adds on the client.
			if (difference == null && !CanShiftByInterval(translationContext, shiftedType))
			{
				if (translationFlags.HasFlag(TranslationFlags.Sql))
					result = translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_Shift);

				return true;
			}

			if (!translationContext.ProviderFlags.CanLowerIntervalShift)
				return true;

			SqlPlaceholderExpression? ticks;

			// An interval type of the provider's own takes the duration as it is, literal or parameter.
			var isNative        = ShiftsByNativeInterval(translationContext, shiftedType);
			var ticksExpression = isNative ? written : TicksOf(amount);

			if (isInlined && !isNative)
				ticksExpression = Expression.Call(typeof(Sql), nameof(Sql.ToSql), [ticksExpression.Type], ticksExpression);

			using (translationContext.UsingColumnDescriptor(null))
			{
				ticks = TranslateNoRequiredExpression(translationContext, ticksExpression, translationFlags, skipIfParameter: false);
			}

			if (ticks == null)
				return true;

			var factory = translationContext.ExpressionFactory;

			// Ticks are cast, because the lowering only does arithmetic on them, and Firebird cannot type a bare
			// parameter that is divided ("Invalid data type for division").
			var shifted = new SqlTemporalArithmeticExpression(
				temporal.Sql,
				isNative ? ticks.Sql : factory.Cast(ticks.Sql, factory.GetDbDataType(typeof(long)), true),
				binaryExpression.NodeType == ExpressionType.Subtract,
				factory.GetDbDataType(shiftedType));

			result = translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, shifted, binaryExpression);

			return true;

			// An absent difference has no ticks, and the shift by it is absent too.
			static Expression TicksOf(Expression difference)
			{
				if (difference.Type == typeof(TimeSpan))
					return Expression.Property(difference, nameof(TimeSpan.Ticks));

				return Expression.Condition(
					Expression.Property(difference, nameof(Nullable<>.HasValue)),
					Expression.Convert(
						Expression.Property(Expression.Property(difference, nameof(Nullable<>.Value)), nameof(TimeSpan.Ticks)),
						typeof(long?)),
					Expression.Constant(null, typeof(long?)));
			}
		}

		/// <summary>
		/// Translates <c>end - start</c> between two date/time values into an elapsed interval.
		/// </summary>
		/// <remarks>
		/// Elapsed time, not a boundary count: <c>Sql.DateDiff</c> answers a different question and would report
		/// one hour between 10:59 and 11:01, where this reports two minutes. The existing per-provider
		/// <c>DateDiffBuilder</c> family implements the boundary contract and deliberately is not reused here.
		/// </remarks>
		Expression? TranslateDateTimeDifference(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
		{
			// Left untranslated rather than reported as an error by name, though the message would be better: an
			// error expression is built here, before the optimizer sees the statement, so it would also sink the
			// shapes that never need the difference at all - start + (end - start) cancels to end and asks nothing
			// of the provider. Those must keep working where the difference itself cannot be lowered.
			if (!translationContext.ProviderFlags.CanLowerIntervalDifference)
				return null;

			var difference = MakeDateDifference(translationContext, binaryExpression, translationFlags);

			return difference == null
				? null
				: translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, difference, binaryExpression);
		}

		/// <summary>
		/// The interval a member is taken from.
		/// </summary>
		/// <remarks>
		/// A date difference is built here rather than left to the registered subtraction, because a provider may
		/// be able to lower a member without being able to lower the bare difference.
		/// </remarks>
		ISqlExpression? TranslateIntervalOperand(ITranslationContext translationContext, Expression? operand, TranslationFlags translationFlags)
		{
			if (operand == null)
				return null;

			if (translationContext.ProviderFlags.CanLowerIntervalPart)
			{
				// A difference that went through a projection arrives as a reference into the anonymous type the
				// projection built, so the shape has to be expanded before it can be recognised at all.
				var subtraction = AsDateDifference(operand)
					?? AsDateDifference(translationContext.Translate(operand, TranslationFlags.Expand));

				if (subtraction != null)
				{
					var difference = MakeDateDifference(translationContext, subtraction, translationFlags);
					if (difference != null)
						return difference;
				}
			}

			var placeholder = TranslateNoRequiredExpression(translationContext, operand, translationFlags);

			return placeholder == null ? null : TryMakeInterval(translationContext, placeholder.Sql);
		}

		static readonly MethodInfo _countInOptional = ((Func<TimeSpan?, long, bool, long?>)CountIn).Method;

		/// <summary>
		/// A duration operand counted in units of <paramref name="perUnit"/> ticks rather than in ticks, rounded the
		/// way the comparison needs.
		/// </summary>
		/// <remarks>
		/// Taking both sides to ticks makes a comparison mean the same thing on both, but it puts the arithmetic on
		/// the column - <c>col * 10000000 &gt; …</c> - and a column under arithmetic cannot use its index. The same
		/// question is asked of the bare column by converting the other side instead, and the conversion is done
		/// where the value is: in the expression, before it ever becomes a parameter. Nothing is written into the
		/// statement that was not going there anyway, so a query differing only by its duration still asks its own
		/// question.
		/// <para>
		/// A duration that lands between two representable values is not simply truncated - that would answer a
		/// different question. Which way the bound moves is what the operator decides: a column counting whole
		/// seconds is above 1.5 exactly when it is above 1, but is at least 1.5 only when it is at least 2. So
		/// <c>&gt;</c> and <c>&lt;=</c> take the floor and <c>&gt;=</c> and <c>&lt;</c> take the ceiling, and each
		/// is exact for a representable duration too, where the two agree.
		/// </para>
		/// </remarks>
		static Expression? BoundIn(ITranslationContext translationContext, Expression duration, long perUnit, bool roundUp)
		{
			// Everything below is written to be run rather than rendered, and the count for a duration that may be
			// absent is a call, which has no rendering at all. So what reaches here has to be a duration that can be
			// worked out without asking the database - and that is not only a value: an operand this translator
			// cannot settle arrives too, a member of a set operation whose branches disagree among them, and it has
			// no count to give. The question is asked before anything is built, and asked without answering it.
			if (!translationContext.CanBeEvaluated(duration))
				return null;

			return ExpressionHelpers.MoveValueMarkerOutside(duration, value =>
			{
				// One that may be absent is counted by a call instead. Written out, the parts it needs - asking
				// whether it is there, and choosing between two answers - are themselves things this translator is
				// registered for, and the conversion would arrive back at itself. A duration that cannot vary loses
				// nothing by it, since one that may be absent is a value looked up rather than written down.
				if (value.Type == typeof(TimeSpan?))
					return Expression.Call(_countInOptional, value, Expression.Constant(perUnit), Expression.Constant(roundUp));

				var ticks = Expression.Property(value, nameof(TimeSpan.Ticks));

				if (perUnit == 1)
					return ticks;

				var quotient = Expression.Divide(
					Expression.Convert(ticks, typeof(decimal)),
					Expression.Constant((decimal)perUnit));

				var rounded = Expression.Call(typeof(Math), roundUp ? nameof(Math.Ceiling) : nameof(Math.Floor), null, quotient);

				return Expression.Convert(rounded, typeof(long));
			});
		}

		/// <summary>
		/// The whole number of <paramref name="perUnit"/>-tick units a duration is above or below, according to
		/// <paramref name="roundUp"/>.
		/// </summary>
		/// <remarks>
		/// A call rather than the arithmetic written into the expression, so that what reaches the statement is one
		/// value worked out beside the duration it came from. Written out, the parts a duration that may be absent
		/// needs - asking whether it is there, and choosing between two answers - are themselves things this
		/// translator is registered for, and the conversion would arrive back at itself.
		/// <para>
		/// Decimal rather than double for the division: a tick count reaches nineteen digits and a double stops
		/// being able to tell two of them apart at sixteen.
		/// </para>
		/// </remarks>
		static long CountIn(TimeSpan duration, long perUnit, bool roundUp)
		{
			if (perUnit == 1)
				return duration.Ticks;

			var quotient = (decimal)duration.Ticks / perUnit;

			return (long)(roundUp ? Math.Ceiling(quotient) : Math.Floor(quotient));
		}

		/// <summary>
		/// The same count for a duration that may be absent, which counts to nothing when it is.
		/// </summary>
		/// <remarks>
		/// A comparison whose bound is absent has nothing to hold a row against and answers no to every one of them,
		/// which is the answer the language gives it.
		/// </remarks>
		static long? CountIn(TimeSpan? duration, long perUnit, bool roundUp)
		{
			return duration is { } present ? CountIn(present, perUnit, roundUp) : null;
		}

		/// <summary>
		/// A <see cref="TimeSpan"/> operand, or one that may be absent, as a whole number of
		/// <paramref name="perUnit"/>-tick units.
		/// </summary>
		/// <remarks>
		/// An operand that could not be worked out leaves the comparison untranslated, which is how it is refused
		/// rather than quietly answered.
		/// <para>
		/// One that may be absent is counted here too, and that is not a convenience. Refused, it would fall back on
		/// the conversion the column carries for reading and writing, which divides and keeps the whole part - right
		/// for storing a duration finer than the column, wrong for asking about one, since it would put the question
		/// to a duration the caller did not ask about.
		/// </para>
		/// </remarks>
		ISqlExpression? ValueIn(ITranslationContext translationContext, Expression operand, TranslationFlags translationFlags, long perUnit, bool roundUp)
		{
			var unwrapped = operand.UnwrapConvert();

			if (unwrapped.Type != typeof(TimeSpan) && unwrapped.Type != typeof(TimeSpan?))
				return null;

			var bound = BoundIn(translationContext, unwrapped, perUnit, roundUp);

			if (bound == null)
				return null;

			// The count is asked for as an expression rather than worked out here, so how the value travels stays
			// the ordinary decision - it becomes a parameter, as an integer in the same position already does.
			// Deciding it here would settle that by accident: the number would be written into the statement, and a
			// query differing only by its duration would ask the previous one's question.
			return translationContext.Translate(bound, translationFlags) is SqlPlaceholderExpression placeholder
				? placeholder.Sql
				: null;
		}

		/// <summary>
		/// A comparison asked of the bare declared column, or <see langword="null"/> when the operands are not a
		/// declared duration against a value, or when the operator cannot be asked that way.
		/// </summary>
		/// <remarks>
		/// Equality is asked as the two comparisons it is made of - at least the duration, and at most it - rather
		/// than built here. Those two round in the directions equality needs without being told to: at least takes
		/// the representable value above and at most the one below, so a duration the column can hold makes them
		/// meet on it, and one it cannot makes them cross over and hold nothing. That is what equality means for a
		/// column that cannot represent the duration asked about, and it is said by asking, not by deciding.
		/// <para>
		/// A duration that may itself be absent gets the same range written in equalities instead, because a range
		/// spelled with bounds has no ends when the duration is absent and so matches nothing - where the language
		/// has an absent duration equal to a column that is absent too.
		/// </para>
		/// <para>
		/// Inequality is not asked this way. It is the complement of that pair, which is a disjunction - and one no
		/// index is going to walk anyway, so the column is left to scale into ticks and the comparison stays a single
		/// predicate.
		/// </para>
		/// </remarks>
		ISqlPredicate? InDeclaredUnit(
			ITranslationContext   translationContext,
			ISqlExpression?       interval,
			Expression            column,
			Expression            other,
			TranslationFlags      translationFlags,
			SqlPredicate.Operator comparison,
			bool                  mirrored)
		{
			if (interval is not SqlIntervalExpression declared)
				return null;

			if (!SqlIntervalUnits.TryGetTicksRatio(declared.IntervalType.Resolution, out var perUnit, out var denominator) || denominator != 1)
				return null;

			// A value on the left asks the mirrored question, so the operator turns with it before the rounding is
			// chosen from it.
			var op = mirrored
				? comparison switch
				{
					SqlPredicate.Operator.Greater        => SqlPredicate.Operator.Less,
					SqlPredicate.Operator.GreaterOrEqual => SqlPredicate.Operator.LessOrEqual,
					SqlPredicate.Operator.Less           => SqlPredicate.Operator.Greater,
					SqlPredicate.Operator.LessOrEqual    => SqlPredicate.Operator.GreaterOrEqual,
					_                                    => comparison,
				}
				: comparison;

			var stored = declared.Value;

			// Above a duration means above everything at or below it, so the bound falls to the representable value
			// underneath. At least a duration means at or above the representable value on top of it.
			ISqlPredicate? Bounded(bool roundUp)
			{
				var bound = ValueIn(translationContext, other, translationFlags, perUnit, roundUp);

				return bound == null ? null : Compare(translationContext, stored, op, bound);
			}

			switch (op)
			{
				case SqlPredicate.Operator.Greater:
				case SqlPredicate.Operator.LessOrEqual:
					return Bounded(roundUp: false);

				case SqlPredicate.Operator.GreaterOrEqual:
				case SqlPredicate.Operator.Less:
					return Bounded(roundUp: true);

				// A column counting ticks represents every duration there is, so the two comparisons would be one
				// written twice.
				case SqlPredicate.Operator.Equal when perUnit == 1:
					return Bounded(roundUp: false);

				case SqlPredicate.Operator.Equal when IsPresentDuration(translationContext, other):
				{
					var pair = Expression.AndAlso(
						Expression.MakeBinary(ExpressionType.GreaterThanOrEqual, column, other),
						Expression.MakeBinary(ExpressionType.LessThanOrEqual,    column, other));

					return translationContext.Translate(pair, translationFlags) is SqlPlaceholderExpression placeholder
						&& placeholder.Sql is ISqlPredicate asked
							? asked
							: null;
				}

				case SqlPredicate.Operator.Equal:
				{
					// The same range, written in equalities. A duration that may be absent needs it written that way:
					// an equality is the only comparison whose absent operand the engine reads as asking for absence,
					// so a range spelled with bounds would lose the row whose duration is absent, which the language
					// has equal to an absent duration. Read as two conditions on one column the pair looks like a
					// contradiction - it is the same two ends as above, and says the same three things: they meet on
					// a duration the column can hold, fall either side of one it cannot, and both go absent together.
					var atLeast = ValueIn(translationContext, other, translationFlags, perUnit, roundUp: true);
					var atMost  = ValueIn(translationContext, other, translationFlags, perUnit, roundUp: false);

					if (atLeast == null || atMost == null)
						return null;

					return translationContext.ExpressionFactory.SearchCondition()
						.Add(Compare(translationContext, stored, SqlPredicate.Operator.Equal, atLeast))
						.Add(Compare(translationContext, stored, SqlPredicate.Operator.Equal, atMost));
				}

				default:
					return null;
			}
		}

		/// <summary>
		/// Whether the operand is a duration whose value is settled before the statement runs and cannot turn out to
		/// be absent.
		/// </summary>
		/// <remarks>
		/// Only such a duration can have its equality written as a range. One that may be absent is equal to a column
		/// that is absent too, and a range spelled with bounds cannot say that.
		/// </remarks>
		static bool IsPresentDuration(ITranslationContext translationContext, Expression operand)
		{
			return translationContext.CanBeEvaluated(operand) && operand.UnwrapConvert().Type == typeof(TimeSpan);
		}

		/// <summary>
		/// Every expression the registries did not claim passes here, which is where a comparison against a
		/// duration's total can be caught.
		/// </summary>
		protected override Expression? TranslateOverrideHandler(ITranslationContext translationContext, Expression memberExpression, TranslationFlags translationFlags)
		{
			if (memberExpression is BinaryExpression binaryExpression
				&& TranslateTotalComparison(translationContext, binaryExpression, translationFlags) is { } translated)
			{
				return translated;
			}

			return base.TranslateOverrideHandler(translationContext, memberExpression, translationFlags);
		}

		/// <summary>
		/// The duration unit a <c>Total*</c> member counts in, when the member is one.
		/// </summary>
		static bool TryGetTotalUnit(MemberInfo member, out SqlIntervalUnit unit)
		{
			unit = default;

			if (member.DeclaringType != typeof(TimeSpan))
				return false;

			switch (member.Name)
			{
				case nameof(TimeSpan.TotalDays)         : unit = SqlIntervalUnit.Day;         return true;
				case nameof(TimeSpan.TotalHours)        : unit = SqlIntervalUnit.Hour;        return true;
				case nameof(TimeSpan.TotalMinutes)      : unit = SqlIntervalUnit.Minute;      return true;
				case nameof(TimeSpan.TotalSeconds)      : unit = SqlIntervalUnit.Second;      return true;
				case nameof(TimeSpan.TotalMilliseconds) : unit = SqlIntervalUnit.Millisecond; return true;
#if NET8_0_OR_GREATER
				case nameof(TimeSpan.TotalMicroseconds) : unit = SqlIntervalUnit.Microsecond; return true;
				case nameof(TimeSpan.TotalNanoseconds)  : unit = SqlIntervalUnit.Nanosecond;  return true;
#endif
				default                                 :                                     return false;
			}
		}

		/// <summary>
		/// A bound written as a count of one unit, counted in another - the column's - and rounded the way the
		/// comparison needs.
		/// </summary>
		static Expression BoundInUnit(Expression total, long perMember, long perUnit, bool roundUp)
		{
			return ExpressionHelpers.MoveValueMarkerOutside(total, value =>
			{
				var scaled = Expression.Divide(
					Expression.Multiply(Expression.Convert(value, typeof(decimal)), Expression.Constant((decimal)perMember)),
					Expression.Constant((decimal)perUnit));

				var rounded = Expression.Call(typeof(Math), roundUp ? nameof(Math.Ceiling) : nameof(Math.Floor), null, scaled);

				return Expression.Convert(rounded, typeof(long));
			});
		}

		/// <summary>
		/// A comparison between a duration's total in some unit and a number, asked of the bare declared column.
		/// </summary>
		Expression? TranslateTotalComparison(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
		{
			var comparison = binaryExpression.NodeType switch
			{
				ExpressionType.GreaterThan        => SqlPredicate.Operator.Greater,
				ExpressionType.GreaterThanOrEqual => SqlPredicate.Operator.GreaterOrEqual,
				ExpressionType.LessThan           => SqlPredicate.Operator.Less,
				ExpressionType.LessThanOrEqual    => SqlPredicate.Operator.LessOrEqual,
				_                                 => (SqlPredicate.Operator?)null,
			};

			if (comparison == null)
				return null;

			if (!IsDurationTotal(binaryExpression.Left) && !IsDurationTotal(binaryExpression.Right))
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var direct =
				TotalInDeclaredUnit(translationContext, binaryExpression.Left, binaryExpression.Right, translationFlags, comparison.Value, mirrored: false)
				?? TotalInDeclaredUnit(translationContext, binaryExpression.Right, binaryExpression.Left, translationFlags, comparison.Value, mirrored: true);

			if (direct == null)
				return null;

			return translationContext.CreatePlaceholder(
				translationContext.CurrentSelectQuery,
				translationContext.ExpressionFactory.SearchCondition().Add(direct),
				binaryExpression);

			static bool IsDurationTotal(Expression operand)
			{
				return operand.UnwrapConvert() is MemberExpression { Expression: not null } member && TryGetTotalUnit(member.Member, out _);
			}
		}

		/// <summary>
		/// The comparison asked of the column the total was read from, or <see langword="null"/> when the operands
		/// are not a declared duration's total against a number.
		/// </summary>
		ISqlPredicate? TotalInDeclaredUnit(
			ITranslationContext   translationContext,
			Expression            total,
			Expression            other,
			TranslationFlags      translationFlags,
			SqlPredicate.Operator comparison,
			bool                  mirrored)
		{
			if (total.UnwrapConvert() is not MemberExpression { Expression: { } duration } member
				|| !TryGetTotalUnit(member.Member, out var memberUnit))
			{
				return null;
			}

			var unwrapped = other.UnwrapConvert();

			if (unwrapped.Type != typeof(double) || !translationContext.CanBeEvaluated(unwrapped))
				return null;

			if (TranslateIntervalOperand(translationContext, duration, translationFlags) is not SqlIntervalExpression declared)
				return null;

			if (!SqlIntervalUnits.TryGetTicksRatio(declared.IntervalType.Resolution, out var perUnit, out var storedDenominator) || storedDenominator != 1)
				return null;

			if (!SqlIntervalUnits.TryGetTicksRatio(memberUnit, out var perMember, out var memberDenominator) || memberDenominator != 1)
				return null;

			var op = mirrored
				? comparison switch
				{
					SqlPredicate.Operator.Greater        => SqlPredicate.Operator.Less,
					SqlPredicate.Operator.GreaterOrEqual => SqlPredicate.Operator.LessOrEqual,
					SqlPredicate.Operator.Less           => SqlPredicate.Operator.Greater,
					SqlPredicate.Operator.LessOrEqual    => SqlPredicate.Operator.GreaterOrEqual,
					_                                    => comparison,
				}
				: comparison;

			var roundUp = op is SqlPredicate.Operator.GreaterOrEqual or SqlPredicate.Operator.Less;

			var bound = translationContext.Translate(BoundInUnit(unwrapped, perMember, perUnit, roundUp), translationFlags) is SqlPlaceholderExpression placeholder
				? placeholder.Sql
				: null;

			return bound == null ? null : Compare(translationContext, declared.Value, op, bound);
		}

		/// <summary>
		/// A comparison between two durations, reading one that is absent the way the language reads it.
		/// </summary>
		/// <remarks>
		/// Every comparison here is written as a filter, and a duration that is not there is neither above nor below
		/// anything - which is what the language says of it, and what the pair standing in for an equality has to say
		/// too: read the other way, an absent duration would come out equal to every duration asked about. The
		/// factory's shorter overloads read <c>&gt;=</c> and <c>&lt;=</c> the other way, for callers putting the
		/// comparison in a <c>CASE</c>, so the reading is stated here rather than taken.
		/// </remarks>
		static ISqlPredicate Compare(ITranslationContext translationContext, ISqlExpression left, SqlPredicate.Operator op, ISqlExpression right)
		{
			var factory = translationContext.ExpressionFactory;

			// The absence of a duration answers no, unless nothing is being read into absence at all.
			var unknownValue = factory.DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : (bool?)null;

			return op switch
			{
				SqlPredicate.Operator.Equal          => factory.Equal(left, right, unknownValue),
				SqlPredicate.Operator.NotEqual       => factory.NotEqual(left, right, unknownValue),
				SqlPredicate.Operator.Greater        => factory.Greater(left, right, unknownValue),
				SqlPredicate.Operator.GreaterOrEqual => factory.GreaterOrEqual(left, right, unknownValue),
				SqlPredicate.Operator.Less           => factory.Less(left, right, unknownValue),
				SqlPredicate.Operator.LessOrEqual    => factory.LessOrEqual(left, right, unknownValue),
				_                                    => throw new InvalidOperationException($"Cannot compare durations with {op}."),
			};
		}

		/// <summary>
		/// Compares two durations by their tick counts rather than by the numbers they happen to be stored as.
		/// </summary>
		/// <remarks>
		/// A duration lowers to its stored amount and nothing more - the unit is put back by the read path, through
		/// the column descriptor. That works for a projection and for nothing else: two durations meeting in a
		/// comparison arrive as bare numbers in whatever units they were declared with, so ninety minutes held as
		/// 1800 seconds and as 18000000000 ticks compare unequal.
		/// <para>
		/// Both sides are taken to ticks instead, which is the one representation every duration has: a declared
		/// column converts through its unit, and an elapsed difference is a tick count already. On a provider with
		/// a native interval type this also stops the two sides having different SQL types.
		/// </para>
		/// </remarks>
		Expression? TranslateIntervalComparison(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
		{
			// What the comparison sends is a tick count, and the column whose value the comparison is being built as
			// - the flag it is assigned to, the column it is compared against - has nothing to say about how a tick
			// count is written. Left in scope its descriptor would be asked anyway, so it is dropped here, as every
			// other translation in this file drops it.
			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var factory  = translationContext.ExpressionFactory;
			var tickType = factory.GetDbDataType(typeof(long));

			var leftInterval  = TranslateIntervalOperand(translationContext, binaryExpression.Left,  translationFlags);
			var rightInterval = TranslateIntervalOperand(translationContext, binaryExpression.Right, translationFlags);

			SqlPredicate.Operator? comparison = binaryExpression.NodeType switch
			{
				ExpressionType.Equal              => SqlPredicate.Operator.Equal,
				ExpressionType.NotEqual           => SqlPredicate.Operator.NotEqual,
				ExpressionType.GreaterThan        => SqlPredicate.Operator.Greater,
				ExpressionType.GreaterThanOrEqual => SqlPredicate.Operator.GreaterOrEqual,
				ExpressionType.LessThan           => SqlPredicate.Operator.Less,
				ExpressionType.LessThanOrEqual    => SqlPredicate.Operator.LessOrEqual,
				_                                 => null,
			};

			if (comparison == null)
				return null;

			// A declared duration against an ordinary value: the value goes into the column's unit rather than the
			// column into ticks, so the column stays bare and whatever index it has is still reachable.
			var direct =
				InDeclaredUnit(translationContext, leftInterval, binaryExpression.Left, binaryExpression.Right, translationFlags, comparison.Value, mirrored: false)
				?? InDeclaredUnit(translationContext, rightInterval, binaryExpression.Right, binaryExpression.Left, translationFlags, comparison.Value, mirrored: true);

			if (direct != null)
			{
				return translationContext.CreatePlaceholder(
					translationContext.CurrentSelectQuery,
					factory.SearchCondition().Add(direct),
					binaryExpression);
			}

			var leftTicks  = leftInterval  != null ? new SqlIntervalPartExpression(leftInterval,  SqlIntervalUnit.Tick, SqlIntervalPartKind.Total, tickType) : ValueIn(translationContext, binaryExpression.Left,  translationFlags, 1, roundUp: false);
			var rightTicks = rightInterval != null ? new SqlIntervalPartExpression(rightInterval, SqlIntervalUnit.Tick, SqlIntervalPartKind.Total, tickType) : ValueIn(translationContext, binaryExpression.Right, translationFlags, 1, roundUp: false);

			if (leftTicks == null || rightTicks == null)
			{
				// The same refusal a member of an unlowerable difference gets, for the same reason: a comparison
				// has to be made by the database, so there is no client-side answer to fall back to, and saying
				// which operation is missing beats reporting that some expression could not be converted.
				if (!translationContext.ProviderFlags.CanLowerIntervalPart
					&& (IsDateDifference(translationContext, binaryExpression.Left) || IsDateDifference(translationContext, binaryExpression.Right)))
				{
					return translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_Difference);
				}

				// The pairing the arithmetic refuses is no more comparable than it is combinable: one side counts a
				// unit the model declared and the other counts whatever a hand-written converter chose, so there is
				// nothing to bring them onto common terms with. Left to the generic handling the two stored numbers
				// are compared as they stand - 1800 seconds against 18000000000 ticks for the same ninety minutes,
				// which answers no rows where the CLR answers one.
				//
				// Refused whether or not SQL is demanded, as the arithmetic is and for the same reason: the error is
				// the pairing itself, so there is no half of it left for a projection to read the two sides through.
				if (leftInterval  != null && IsUndeclaredStorage(translationContext, binaryExpression.Right, translationFlags)
					|| rightInterval != null && IsUndeclaredStorage(translationContext, binaryExpression.Left,  translationFlags))
				{
					return translationContext.CreateErrorExpression(binaryExpression, ErrorHelper.Error_Interval_UndeclaredOperand);
				}

				return null;
			}

			return translationContext.CreatePlaceholder(
				translationContext.CurrentSelectQuery,
				factory.SearchCondition().Add(Compare(translationContext, leftTicks, comparison.Value, rightTicks)),
				binaryExpression);
		}

		/// <summary>
		/// Whether an operand is the difference between two date/time values, in either the shape it was written
		/// in or the one a projection leaves behind, that the database would be asked to measure.
		/// </summary>
		/// <remarks>
		/// A difference of two client values is not one: <see cref="MakeDateDifference"/> leaves it to .NET, so a
		/// provider that cannot measure a difference has nothing to refuse there.
		/// </remarks>
		static bool IsDateDifference(ITranslationContext translationContext, Expression? operand)
		{
			if (operand == null)
				return false;

			var subtraction = AsDateDifference(operand)
				?? AsDateDifference(translationContext.Translate(operand, TranslationFlags.Expand));

			return subtraction != null
				&& !(translationContext.CanBeEvaluatedOnClient(subtraction.Left) && translationContext.CanBeEvaluatedOnClient(subtraction.Right));
		}

		/// <summary>
		/// The expression as a subtraction of two date/time values of the same type, or <see langword="null"/>.
		/// </summary>
		/// <remarks>
		/// A subtraction with a nullable operand is lifted to <see cref="Nullable{T}"/> of <see cref="TimeSpan"/>, and
		/// a member of it is read through <c>.Value</c> or a cast back to <see cref="TimeSpan"/>. Either is looked
		/// through: it is the same difference, and a provider that lowers only a member of one has no other route to
		/// it.
		/// </remarks>
		static BinaryExpression? AsDateDifference(Expression? expression)
		{
			if (expression is MemberExpression { Expression: { } lifted } valueAccess && valueAccess.Member.IsNullableValueMember())
				expression = lifted;
			else if (expression is UnaryExpression { NodeType: ExpressionType.Convert, Operand: var operand } convert && operand.Type.IsNullableType && operand.Type.ToUnderlying() == convert.Type)
				expression = operand;

			if (expression is not BinaryExpression { NodeType: ExpressionType.Subtract } subtraction)
				return null;

			var left  = subtraction.Left.Type.ToUnderlying();
			var right = subtraction.Right.Type.ToUnderlying();

			return left == right && (left == typeof(DateTime) || left == typeof(DateTimeOffset)) ? subtraction : null;
		}

		SqlIntervalDifferenceExpression? MakeDateDifference(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
		{
			// A subtraction with no column in it at all is left to .NET, as TranslateDateTimeAddMember leaves its own:
			// the client already has the exact value, and the database would only measure it again at its own,
			// possibly coarser, resolution.
			if (translationContext.CanBeEvaluatedOnClient(binaryExpression.Left) && translationContext.CanBeEvaluatedOnClient(binaryExpression.Right))
				return null;

			// Both operands are dates, so whatever column the difference itself is assigned to or compared with -
			// a number, as a rule - says nothing about either of them, and a parameter typed by it would be bound
			// as that number.
			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			// Parameters are taken, as for a shift: measuring from a fixed date - a variable, an argument - is the
			// ordinary case, and skipping it leaves the member with nothing to lower, so a filter or an ordering on
			// it is refused outright.
			var left = TranslateNoRequiredExpression(translationContext, binaryExpression.Left, translationFlags, skipIfParameter: false);
			if (left == null)
				return null;

			var right = TranslateNoRequiredExpression(translationContext, binaryExpression.Right, translationFlags, skipIfParameter: false);
			if (right == null)
				return null;

			var factory = translationContext.ExpressionFactory;
			var type    = factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Int64);

			return new SqlIntervalDifferenceExpression(right.Sql, left.Sql, type, SqlIntervalType.ClrTimeSpan);
		}

		Expression? TranslateTimeSpanNegate(ITranslationContext translationContext, UnaryExpression unaryExpression, TranslationFlags translationFlags)
		{
			var placeholder = TranslateNoRequiredExpression(translationContext, unaryExpression.Operand, translationFlags);
			if (placeholder == null)
				return null;

			var factory  = translationContext.ExpressionFactory;
			var interval = TryMakeInterval(translationContext, placeholder.Sql);

			ISqlExpression negated;

			switch (interval)
			{
				// Negating the stored amount negates the interval whatever the unit, as long as the storage is
				// signed. An unsigned storage cannot hold the result, so leave it untranslated.
				case SqlIntervalExpression stored when stored.IntervalType.IsSigned:
					negated = new SqlIntervalExpression(
						factory.Negate(stored.Type, stored.Value),
						stored.Type,
						stored.IntervalType);
					break;

				// -(End - Start) is Start - End exactly, with no arithmetic and so no chance of overflow.
				case SqlIntervalDifferenceExpression difference:
					negated = new SqlIntervalDifferenceExpression(
						difference.End,
						difference.Start,
						difference.Type,
						difference.IntervalType);
					break;

				default:
					return null;
			}

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, negated, unaryExpression);
		}

		/// <summary>
		/// Wraps a translated expression as an interval, provided the mapping says what unit it is stored in.
		/// </summary>
		/// <remarks>
		/// Returning <see langword="null"/> when no unit is declared is what keeps duration support opt-in: an
		/// undeclared <see cref="TimeSpan"/> column falls back to whatever it means today rather than being
		/// reinterpreted as a tick count.
		/// </remarks>
		private protected static ISqlExpression? TryMakeInterval(ITranslationContext translationContext, ISqlExpression expression)
		{
			// Already an interval: a mapped duration wrapped earlier, or a computed difference, which is an
			// interval by construction and needs no unit of its own - the provider lowers it to ticks.
			if (expression is SqlIntervalExpression or SqlIntervalDifferenceExpression)
				return expression;

			// An interval a translator produced arrives inside whatever carried it out of a subquery, an aggregate or an
			// outer join, which has no descriptor to read a unit off - the interval it carries says what it is.
			if (CarriedInterval(expression) is { } carried && !ReferenceEquals(carried, expression))
				return new SqlIntervalExpression(expression, carried.Type, carried.IntervalType);

			var descriptor = QueryHelper.GetColumnDescriptor(expression);
			var unit       = descriptor?.DurationUnit;
			if (unit == null)
				return null;

			// The type comes from the same descriptor that supplies the unit, so the node carries the *model*
			// type (TimeSpan) with the storage DataType. Carrying the storage system type instead would make
			// QueryHelper.GetColumnDescriptor drop this expression when walking back to the column - its binary
			// branch requires the expression's SystemType to still match the column's - and the read path would
			// then miss the value converter and read the amount as raw ticks.
			var type = descriptor!.GetDbDataType(true);

			return new SqlIntervalExpression(expression, type, SqlIntervalType.ForDuration(unit.Value));
		}

		/// <summary>
		/// The interval an expression carries through the wrappers that pass a value on unchanged: a column (of a
		/// column), a nullable wrapper, an aggregate that answers one of its elements, a condition both of whose arms
		/// carry the same kind of interval.
		/// </summary>
		static SqlIntervalExpression? CarriedInterval(ISqlExpression expression)
		{
			switch (expression)
			{
				case SqlIntervalExpression interval:
					return interval;

				case SqlColumn column:
					return CarriedInterval(column.Expression);

				case SqlNullabilityExpression nullability:
					return CarriedInterval(nullability.SqlExpression);

				case SqlExtendedFunction { ArgumentDomain: SqlArgumentDomain.Element, Arguments: [var argument] }:
					return CarriedInterval(argument.Expression);

				case SqlConditionExpression condition:
				{
					var whenTrue  = CarriedInterval(condition.TrueValue);
					var whenFalse = CarriedInterval(condition.FalseValue);

					return whenTrue != null && whenFalse != null && whenTrue.IntervalType == whenFalse.IntervalType
						? whenTrue
						: null;
				}

				default:
					return null;
			}
		}

		Expression? TranslateTimeSpanMember(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags, SqlIntervalUnit unit, SqlIntervalPartKind kind, SqlIntervalUnit? within)
		{
			// A component the provider's measurement cannot distinguish is not an imprecise answer but a constant
			// zero: the count it is taken from was rounded first, so nothing is left inside the unit the component
			// is counted within.
			//
			// The test is against that enclosing unit, not against the component's own. Nanoseconds is finer than
			// a tick and still meaningful - a tick is a hundred nanoseconds, so the component runs 0, 100, ... 900
			// within a microsecond - while microseconds against a millisecond measurement really is always zero.
			//
			// Reported as an error expression rather than by returning null, because the two are not the same
			// here. An error only propagates where SQL is actually required - a projection still falls back to
			// .NET, which holds both dates and answers exactly - so this keeps the correct answer where one is
			// possible and replaces the generic "could not be converted" with the reason where it is not.
			//
			// Totals are left alone: they scale the whole count rather than reading inside a coarser unit, so a
			// coarser measurement makes them quantised but still meaningful.
			//
			// Asked of the resolved operand rather than up front, because the limit belongs to measuring elapsed
			// time and not to durations in general: a column declared in ticks holds its own sub-second part
			// exactly, whatever the provider's own difference would have rounded to.

			var interval = TranslateIntervalOperand(translationContext, memberExpression.Expression, translationFlags);

			if (interval == null)
			{
				// Asking a member of a difference is a point where SQL is genuinely wanted, so a provider that
				// cannot measure one says so by name here rather than leaving the whole expression to fail as
				// something that could not be converted. Named at the member and not at the difference itself
				// because that would be too early: the forms that cancel before any provider is asked - start +
				// (end - start) is end - would be sunk along with it, and they need nothing from the provider.
				//
				// An error only propagates where SQL is required, so a projection still falls back to .NET and
				// answers exactly, which is what these providers do for a difference they can compute on the row.
				if (!translationContext.ProviderFlags.CanLowerIntervalPart && IsDateDifference(translationContext, memberExpression.Expression))
					return translationContext.CreateErrorExpression(memberExpression, ErrorHelper.Error_Interval_Difference);

				return null;
			}

			// A duration stored below a tick has no member lowering anywhere: reaching a tick count from it needs a
			// division, and neither path that serves a member chooses a rounding rule for one, because providers
			// disagree about which way a negative value goes.
			//
			// Left untranslated rather than refused by name, and that choice is what decides where the member still
			// works. Untranslated, a projection reads the column and computes the member in .NET, which answers
			// exactly; an error expression would take that away and refuse everywhere. What remains refused is the
			// use that genuinely requires SQL - a predicate, an ordering, an explicit Sql.AsSql - and it is refused
			// as an expression that could not be converted rather than as a limit of the current provider, which
			// this is not.
			if (QueryHelper.UnwrapNullablity(interval) is SqlIntervalExpression { IntervalType.Domain: SqlIntervalDomain.Duration } stored
				&& (!SqlIntervalUnits.TryGetTicksRatio(stored.IntervalType.Resolution, out _, out var storedDenominator) || storedDenominator != 1))
			{
				return null;
			}

			var resolution = translationContext.ProviderFlags.IntervalResolution;

			if (kind == SqlIntervalPartKind.Component
				&& within is { } enclosing
				&& QueryHelper.UnwrapNullablity(interval) is SqlIntervalDifferenceExpression
				&& !SqlIntervalUnits.IsFinerThan(resolution, enclosing))
			{
				// Only where SQL is required, for the reason the total below gives: an error expression refuses
				// everywhere, so raising one unconditionally takes the .NET answer away from a projection along
				// with the SQL one - which is the opposite of what naming the reason here was for.
				if (!translationFlags.HasFlag(TranslationFlags.Sql))
					return null;

				return translationContext.CreateErrorExpression(
					memberExpression,
					string.Format(
						CultureInfo.InvariantCulture,
						ErrorHelper.Error_Interval_ComponentBelowResolution,
						unit.ToString().ToLowerInvariant(),
						resolution.ToString().ToLowerInvariant()));
			}

			// A total below the resolution is quantised rather than meaningless, so it is built - except where the
			// provider cannot reach one at all. Without a tick count to divide there is nothing to scale and no date
			// part fine enough to name, so every lowering declines and the node reaches the SQL builder, whose only
			// answer is to throw.
			//
			// Which of the two refusals it is depends on what the caller asked for, because an error expression
			// refuses everywhere - measured, not assumed. Where SQL is genuinely required the member cannot be
			// answered at all, so it is refused by name. Where it is not, returning null leaves the member readable
			// and a projection computes it in .NET from both dates, exactly.
			if (kind == SqlIntervalPartKind.Total
				&& !translationContext.ProviderFlags.CanMeasureDifferenceInTicks
				&& QueryHelper.UnwrapNullablity(interval) is SqlIntervalDifferenceExpression
				&& SqlIntervalUnits.IsFinerThan(unit, resolution))
			{
				return translationFlags.HasFlag(TranslationFlags.Sql)
					? translationContext.CreateErrorExpression(memberExpression, ErrorHelper.Error_Interval_Member)
					: null;
			}

			var resultType = translationContext.ExpressionFactory.GetDbDataType(memberExpression.Type);
			var part       = new SqlIntervalPartExpression(interval, unit, kind, resultType, within);

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, part, memberExpression);
		}

		Expression? TranslateDateTimeMember(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags, Sql.DateParts datepart)
		{
			var placeholder = TranslateNoRequiredExpression(translationContext, memberExpression.Expression, translationFlags);
			if (placeholder == null)
				return null;

			var converted = TranslateDateTimeDatePart(translationContext, translationFlags, placeholder.Sql, datepart);
			if (converted == null)
				return null;

			//TODO: Why?
			if (datepart == Sql.DateParts.WeekDay)
				converted = translationContext.ExpressionFactory.Decrement(converted);

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		/// <summary>
		/// Demotes a bound zone to a constant where the provider's grammar demands one, the way <c>Sql.Constant</c>
		/// does it. The value is then rendered inline, and a demoted parameter makes the statement
		/// parameter-dependent, so its SQL is rebuilt for each execution instead of a cached command being reused -
		/// which is what stops one zone's statement being served for another.
		/// <para>
		/// A copy rather than a flag flipped in place: <c>ParametersContext</c> hands out one instance per accessor
		/// id, so mutating it would inline the same captured value everywhere else it appears in the query too.
		/// </para>
		/// </summary>
		static ISqlExpression ZoneOperand(ITranslationContext translationContext, ISqlExpression zone)
		{
			if (translationContext.ProviderFlags.RequiresConstantTimeZone && zone is SqlParameter { IsQueryParameter: true } parameter)
				return parameter.WithIsQueryParameter(false);

			return zone;
		}

		static readonly MethodInfo _atTimeZoneFromOffset   = MemberHelper.MethodOf(() => Sql.AtTimeZone((DateTimeOffset?)null, ""));
		static readonly MethodInfo _atTimeZoneFromDateTime = MemberHelper.MethodOf(() => Sql.AtTimeZone((DateTime?)null,       ""));
		static readonly MethodInfo _convertTimeByZoneId    = MemberHelper.MethodOf(() => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(default(DateTimeOffset), ""));

		/// <summary>
		/// Matches any spelling of the conversion in an operand that has not been translated yet.
		/// </summary>
		/// <remarks>
		/// Every spelling has to be recognised, or the BCL one becomes a second-class citizen: it would be
		/// translated as a standalone value, refused on a provider that cannot carry an offset, and take the whole
		/// member down with it.
		/// </remarks>
		static bool TryMatchZoneConversion(Expression? operand, [NotNullWhen(true)] out MethodCallExpression? call)
		{
			call = null;

			var expr = operand?.UnwrapConvert();

			// Sql.AtTimeZone answers DateTimeOffset?, so a member read off it always arrives through the nullable
			// wrapper rather than as the call itself.
			if (expr is MemberExpression { Member: { Name: "Value", DeclaringType: { IsGenericType: true } declaringType } } member
				&& declaringType.GetGenericTypeDefinition() == typeof(Nullable<>))
			{
				expr = member.Expression?.UnwrapConvert();
			}

			if (expr is not MethodCallExpression matched)
				return false;

			if (matched.Method != _atTimeZoneFromOffset && matched.Method != _atTimeZoneFromDateTime && matched.Method != _convertTimeByZoneId)
				return false;

			call = matched;

			return true;
		}

		/// <summary>
		/// Has the server calculate the operands of a conversion that the client cannot do: the BCL one has a .NET answer,
		/// <see cref="Sql.AtTimeZone(DateTimeOffset?, string)"/> has none.
		/// </summary>
		static IDisposable? UsingOperandsOf(ITranslationContext translationContext, MethodCallExpression zoneConversion)
		{
			return zoneConversion.Method == _convertTimeByZoneId ? null : translationContext.UsingServerCalculation();
		}

		/// <summary>
		/// Whether only the server has the zone of <paramref name="date"/>: the client is given the date without it where the
		/// provider has no type for the offset, and has no answer for <c>Sql.AtTimeZone</c> itself.
		/// </summary>
		static bool HasZoneOnServerOnly(ITranslationContext translationContext, Expression? date, ISqlExpression? zone)
		{
			return zone != null
				&& !IsUtc(zone)
				&& !CanLowerConversion(translationContext, SqlTimeZoneConversionKind.ConvertZone, zone)
				&& !(TryMatchZoneConversion(date, out var call) && call.Method == _convertTimeByZoneId);
		}

		/// <summary>
		/// Recognises <see cref="Sql.AtTimeZone(DateTimeOffset?, string)"/> in the operand <em>before</em> it is
		/// translated, and builds the reading frame straight from its arguments.
		/// </summary>
		/// <remarks>
		/// Needed as well as the AST-level rule below, not instead of it. A conversion the provider cannot lower is
		/// refused while the operand is being translated, so by the time a translated operand exists there is nothing
		/// left to read a frame from - the whole expression has already been refused. Stripping the conversion
		/// here is what lets a component be read in a named zone on a provider that has no type able to carry that
		/// zone's offset, which is most of them.
		/// </remarks>
		ISqlExpression? FrameFromZonedOperand(ITranslationContext translationContext, Expression? operand, out ISqlExpression? zone, out SqlTimeZoneConversionExpression? zoned)
		{
			zone  = null;
			zoned = null;

			if (!TryMatchZoneConversion(operand, out var call))
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);
			using var operandsScope   = UsingOperandsOf(translationContext, call);

			if (!translationContext.TranslateToSqlExpression(call.Arguments[0].UnwrapConvert(), out var value, out _))
				return null;

			var factory = translationContext.ExpressionFactory;

			// Attaching a zone and then reading the wall clock back in that same zone is the identity, so the
			// DateTime overload contributes no conversion at all. The zone is still reported: an operation whose own
			// result is a DateTimeOffset re-attaches it afterwards, and the provider default names a different zone.
			if (call.Method == _atTimeZoneFromDateTime)
			{
				if (!translationContext.TranslateToSqlExpression(call.Arguments[1], out var attachedZone, out _))
					return null;

				zone  = ZoneOperand(translationContext, attachedZone);
				zoned = new SqlTimeZoneConversionExpression(value, zone, SqlTimeZoneConversionKind.AttachZone, factory.GetDbDataType(typeof(DateTimeOffset)));

				return value;
			}

			if (!translationContext.ProviderFlags.CanLowerTimeZoneConversion(SqlTimeZoneConversionKind.ToWallTime))
				return null;

			if (!CarriesOffset(translationContext, value))
				return null;

			if (!translationContext.TranslateToSqlExpression(call.Arguments[1], out var zoneExpression, out _))
				return null;

			zoneExpression = ZoneOperand(translationContext, zoneExpression);
			zone           = zoneExpression;
			zoned          = new SqlTimeZoneConversionExpression(value, zoneExpression, SqlTimeZoneConversionKind.ConvertZone, factory.GetDbDataType(typeof(DateTimeOffset)));

			return new SqlTimeZoneConversionExpression(
				value,
				zoneExpression,
				SqlTimeZoneConversionKind.ToWallTime,
				WallClockType(translationContext));
		}

		/// <summary>
		/// The instant an operand denotes, with any offset relabelling dropped.
		/// </summary>
		/// <remarks>
		/// <c>ConvertZone</c> is instant-preserving, so a member that reads the instant can take the conversion's
		/// own operand and never ask the provider to lower a conversion it may not have. Attaching a zone to a wall
		/// clock is the opposite - it is what defines the instant - so that one is kept.
		/// </remarks>
		ISqlExpression? InstantFromZonedOperand(ITranslationContext translationContext, Expression? operand)
		{
			if (!TryMatchZoneConversion(operand, out var call))
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);
			using var operandsScope   = UsingOperandsOf(translationContext, call);

			if (!translationContext.TranslateToSqlExpression(call.Arguments[0].UnwrapConvert(), out var value, out _))
				return null;

			if (call.Method != _atTimeZoneFromDateTime)
				return value;

			if (!translationContext.ProviderFlags.CanLowerTimeZoneConversion(SqlTimeZoneConversionKind.AttachZone))
				return null;

			if (!translationContext.TranslateToSqlExpression(call.Arguments[1], out var zoneExpression, out _))
				return null;

			var factory = translationContext.ExpressionFactory;

			return new SqlTimeZoneConversionExpression(
				value,
				ZoneOperand(translationContext, zoneExpression),
				SqlTimeZoneConversionKind.AttachZone,
				factory.GetDbDataType(typeof(DateTimeOffset)));
		}

		/// <summary>
		/// Brings an operand into the reading frame, whichever way the zone was named - by a conversion in the
		/// expression, by one already in the translated AST, or by the provider default.
		/// </summary>
		ISqlExpression? FramedOperand(ITranslationContext translationContext, Expression? operand, TranslationFlags translationFlags, out SqlErrorExpression? error)
		{
			error = null;

			// Expression level first: a conversion the provider cannot materialise would be refused during the
			// operand's own translation, taking the whole member down with it.
			var framed = FrameFromZonedOperand(translationContext, operand, out _, out _);
			if (framed != null)
				return framed;

			var placeholder = TranslateNoRequiredExpression(translationContext, operand, translationFlags);
			if (placeholder == null)
				return null;

			return DateTimeOffsetFrame(translationContext, placeholder.Sql, operand, translationFlags, forShift: false, out _, out _, out error);
		}

		/// <summary>
		/// The instant an operand denotes, for a member whose answer does not depend on the offset the value carries.
		/// </summary>
		ISqlExpression? InstantFromOperand(ITranslationContext translationContext, Expression? operand, TranslationFlags translationFlags)
		{
			var instant = InstantFromZonedOperand(translationContext, operand);

			if (instant == null)
			{
				var placeholder = TranslateNoRequiredExpression(translationContext, operand, translationFlags);
				if (placeholder == null)
					return null;

				instant = QueryHelper.UnwrapNullablity(placeholder.Sql) is SqlTimeZoneConversionExpression { Kind: SqlTimeZoneConversionKind.ConvertZone } conversion
					? conversion.Value
					: placeholder.Sql;
			}

			return CarriesOffset(translationContext, instant) ? instant : null;
		}

		/// <summary>
		/// Types a framed value as the zone-less reading it denotes.
		/// </summary>
		/// <remarks>
		/// Where the frame is the identity the value still carries an offset in SQL, so this is a real cast rather
		/// than a relabel: a reader asked for a <see cref="DateTime"/> cannot take an offset-carrying column. The
		/// cast is mandatory because dropping it would hand back the offset-carrying value the member exists to
		/// remove.
		/// </remarks>
		ISqlExpression AsWallClock(ITranslationContext translationContext, ISqlExpression framed)
		{
			var factory = translationContext.ExpressionFactory;

			if (!CarriesOffset(translationContext, framed))
				return framed;

			return factory.Cast(framed, WallClockType(translationContext), isMandatory: true);
		}

		/// <summary>
		/// Whether a translated value carries an offset in SQL. A <see cref="DateTimeOffset"/> mapped onto a column
		/// without one has neither an offset nor an instant there: only the round trip gives it one, and each
		/// provider gives a different one. A member reading either is left to .NET, which reads the round trip.
		/// </summary>
		bool CarriesOffset(ITranslationContext translationContext, ISqlExpression value)
		{
			var mappingSchema = translationContext.MappingSchema;

			if (!StoresInstant(QueryHelper.GetDbDataType(value, mappingSchema)))
				return false;

			return !AnswersADateTimeOffset(value, mappingSchema, withOffset: false);
		}

		/// <summary>
		/// Whether a value of this type holds an instant in SQL, so that a reading frame and a zone conversion apply
		/// to it - the question <see cref="CarriesOffset"/> asks of every value a <see cref="DateTimeOffset"/> can be
		/// answered from.
		/// </summary>
		/// <remarks>
		/// <see cref="DataType.DateTimeOffset"/> by default, the type that keeps an offset beside the instant. A
		/// provider whose <see cref="DateTimeOffset"/> is written as the UTC instant into a type without an offset
		/// answers for that type too - on such a provider the value is still an instant, read back at
		/// <c>+00:00</c>. A type the provider writes as a date or a wall clock is not one.
		/// </remarks>
		protected virtual bool StoresInstant(DbDataType type)
		{
			return type.DataType == DataType.DateTimeOffset;
		}

		/// <summary>
		/// The type a wall-clock reading is given: what a zone conversion to a wall clock, and a value cast down to
		/// one, are typed as.
		/// </summary>
		/// <remarks>
		/// <see cref="DataType.DateTime2"/> by default. A provider with no such type names the one its dialect
		/// can cast to and write, since a value compared with the reading is typed from it.
		/// </remarks>
		protected virtual DbDataType WallClockType(ITranslationContext translationContext)
		{
			return translationContext.ExpressionFactory.GetDbDataType(typeof(DateTime)).WithDataType(DataType.DateTime2);
		}

		/// <summary>
		/// Whether any value <paramref name="expression"/> can answer is a <see cref="DateTimeOffset"/> that carries an
		/// offset in SQL, or, when <paramref name="withOffset"/> is false, one that does not. A COALESCE, a CASE, an
		/// aggregate answering one of its values and a column of a subquery, CTE or set operation are typed from one
		/// of their values, so either kind can hide behind the other. A condition is not followed, since it never
		/// becomes the result, and neither is a NULL, which answers no value.
		/// </summary>
		bool AnswersADateTimeOffset(ISqlExpression expression, MappingSchema mappingSchema, bool withOffset)
		{
			return AnyAnsweredValue(
				expression,
				value => value.SystemType is { } type
					&& type.UnwrapNullableType() == typeof(DateTimeOffset)
					&& StoresInstant(QueryHelper.GetDbDataType(value, mappingSchema)) == withOffset,
				0);
		}

		/// <summary>
		/// Whether any value <paramref name="expression"/> can answer is not a stored column: a captured value, a
		/// literal, the current time or anything computed, which can hide one of them.
		/// </summary>
		static bool AnswersAnOutsideValue(ISqlExpression expression)
		{
			return AnyAnsweredValue(expression, static value => value is not SqlFieldBase, 0);
		}

		/// <summary>
		/// Whether <paramref name="predicate"/> holds for any value <paramref name="expression"/> can answer.
		/// </summary>
		static bool AnyAnsweredValue(ISqlExpression expression, Func<ISqlExpression, bool> predicate, int depth)
		{
			// A recursive CTE refers back to itself; past this depth the value is taken at its declared type.
			if (depth > 32)
				return false;

			depth++;

			switch (expression)
			{
				case SqlNullabilityExpression nullability:
					return AnyAnsweredValue(nullability.SqlExpression, predicate, depth);

				case SqlCoalesceExpression coalesce:
					foreach (var operand in coalesce.Expressions)
					{
						if (AnyAnsweredValue(operand, predicate, depth))
							return true;
					}

					return false;

				case SqlConditionExpression condition:
					return AnyAnsweredValue(condition.TrueValue,  predicate, depth)
						|| AnyAnsweredValue(condition.FalseValue, predicate, depth);

				case SqlCaseExpression caseExpression:
					foreach (var item in caseExpression.Cases)
					{
						if (AnyAnsweredValue(item.ResultExpression, predicate, depth))
							return true;
					}

					return caseExpression.ElseExpression != null && AnyAnsweredValue(caseExpression.ElseExpression, predicate, depth);

				case SqlExtendedFunction { ArgumentDomain: SqlArgumentDomain.Element } function:
					foreach (var argument in function.Arguments)
					{
						if (AnyAnsweredValue(argument.Expression, predicate, depth))
							return true;
					}

					return false;

				case SqlCteTableField { CteField.Column: { } cteColumn }:
					return AnyAnsweredValue(cteColumn, predicate, depth);

				case SqlColumn column:
				{
					if (AnyAnsweredValue(column.Expression, predicate, depth))
						return true;

					// A set operation's columns are the first query's; the other branches answer through theirs.
					if (column.Parent is { HasSetOperators: true } query)
					{
						var index = query.Select.Columns.IndexOf(column);

						foreach (var setOperator in query.SetOperators)
						{
							var columns = setOperator.SelectQuery.Select.Columns;

							if (index >= 0 && index < columns.Count && AnyAnsweredValue(columns[index], predicate, depth))
								return true;
						}
					}

					return false;
				}

				case SqlValue { Value: null }:
					return false;

				default:
					return predicate(expression);
			}
		}

		/// <summary>
		/// Puts a value produced inside a reading frame back into the frame the caller expects, so that an operation
		/// answering a <see cref="DateTimeOffset"/> keeps the offset its .NET counterpart would.
		/// </summary>
		/// <remarks>
		/// Re-attaching is exact only for a fixed offset or <c>'UTC'</c>. A named zone has to be re-attached with the
		/// offset the source had in it, which .NET keeps through the arithmetic: attaching the name again resolves
		/// the offset at the shifted wall clock, an hour off once the shift crosses a transition. Where the frame came
		/// from the provider default, only the provider knows how to get back - which is why
		/// <paramref name="original"/> is passed: an offset-preserving provider has to read the stored offset off
		/// the operand to restore it.
		/// </remarks>
		ISqlExpression? UnframeDateTimeOffset(ITranslationContext translationContext, ISqlExpression original, ISqlExpression framed, ISqlExpression? zone, SqlTimeZoneConversionExpression? zoned)
		{
			var factory    = translationContext.ExpressionFactory;
			var zonedType  = factory.GetDbDataType(typeof(DateTimeOffset));

			if (zone == null)
			{
				// The frame left a value stored without an offset where it was, so there is nothing to come back from.
				if (!CarriesOffset(translationContext, original))
					return framed;

				return FromDateTimeOffsetFrame(translationContext, original, framed, zonedType);
			}

			if (!CanLowerConversion(translationContext, SqlTimeZoneConversionKind.AttachZone, zone))
				return null;

			if (zoned != null && IsNamedZone(zone))
				return FromNamedZoneFrame(translationContext, zoned, framed, zonedType);

			return new SqlTimeZoneConversionExpression(framed, zone, SqlTimeZoneConversionKind.AttachZone, zonedType);
		}

		static bool IsNamedZone(ISqlExpression zone)
		{
			if (zone.SystemType == typeof(TimeSpan) || zone.SystemType == typeof(TimeSpan?))
				return false;

			return !IsUtc(zone);
		}

		static bool IsUtc(ISqlExpression zone)
		{
			return QueryHelper.UnwrapNullablity(zone) is SqlValue { Value: "UTC" };
		}

		/// <summary>
		/// Whether the provider can render the conversion to <paramref name="zone"/>, asked as a fixed offset where
		/// <see cref="IsNamedZone"/> says it is one: a dialect can have one capability without the other.
		/// </summary>
		static bool CanLowerConversion(ITranslationContext translationContext, SqlTimeZoneConversionKind kind, ISqlExpression zone)
		{
			return IsNamedZone(zone)
				? translationContext.ProviderFlags.CanLowerTimeZoneConversion(kind)
				: translationContext.ProviderFlags.CanLowerFixedOffsetConversion(kind);
		}

		/// <summary>
		/// The expression a <see cref="DateTimeOffset"/> member must be read from, so that the answer agrees with
		/// what the CLR computes on the value as this provider round-trips it.
		/// </summary>
		/// <remarks>
		/// Decided from the <em>translated</em> operand rather than from the shape the user wrote, so it holds
		/// however the expression was spelled - directly, through a projection, or via a <c>TimeZoneInfo</c> call
		/// that was replaced on the way in. A conversion already in hand names the frame explicitly and replaces the
		/// provider default; anything else takes the default.
		/// <para>
		/// Reading through a conversion produces one operator, not two: <c>ToWallTime</c> over the conversion's own
		/// operand rather than a frame applied on top of an already-converted value.
		/// </para>
		/// </remarks>
		ISqlExpression? DateTimeOffsetFrame(ITranslationContext translationContext, ISqlExpression value, Expression? basedOn, TranslationFlags translationFlags, bool forShift, out ISqlExpression? zone, out SqlTimeZoneConversionExpression? zoned, out SqlErrorExpression? error)
		{
			zone  = null;
			zoned = null;
			error = null;

			if (QueryHelper.UnwrapNullablity(value) is SqlTimeZoneConversionExpression conversion)
			{
				switch (conversion.Kind)
				{
					// Attaching a zone and then reading the wall clock back in that same zone is the identity.
					case SqlTimeZoneConversionKind.AttachZone:
						zone  = conversion.Zone;
						zoned = conversion;
						return conversion.Value;

					// Already a wall clock. The node is what says so - the declared DbDataType cannot be trusted
					// here, because a provider that builds its zoned "now" from a raw format string can label a
					// wall-clock reading as offset-carrying, and framing it a second time shifts it by the zone.
					case SqlTimeZoneConversionKind.ToWallTime:
						zone  = conversion.Zone;
						zoned = new SqlTimeZoneConversionExpression(
							conversion.Value,
							conversion.Zone,
							SqlTimeZoneConversionKind.ConvertZone,
							translationContext.ExpressionFactory.GetDbDataType(typeof(DateTimeOffset)));
						return conversion;

					case SqlTimeZoneConversionKind.ConvertZone:
					{
						if (!CanLowerConversion(translationContext, SqlTimeZoneConversionKind.ToWallTime, conversion.Zone))
							return null;

						// A fixed offset goes where a zone name goes, and no dialect takes one there for this
						// direction - so it is refused rather than spelled into SQL no server parses.
						if (conversion.Zone.SystemType == typeof(TimeSpan) || conversion.Zone.SystemType == typeof(TimeSpan?))
						{
							if (basedOn != null && translationFlags.HasFlag(TranslationFlags.Sql))
								error = translationContext.CreateErrorExpression(basedOn, ErrorHelper.Error_TimeZone_OffsetFrame);

							return null;
						}

						zone  = conversion.Zone;
						zoned = conversion;

						return new SqlTimeZoneConversionExpression(
							conversion.Value,
							conversion.Zone,
							SqlTimeZoneConversionKind.ToWallTime,
							WallClockType(translationContext));
					}
				}
			}

			// Only a value that actually carries an offset has a frame to be brought out of: a DateTimeOffset mapped
			// onto a column without one, or a reading that is already zone-less, would otherwise be converted a
			// second time and shifted by the zone. UnframeDateTimeOffset makes the same test on the way back.
			if (!CarriesOffset(translationContext, value))
			{
				var mappingSchema = translationContext.MappingSchema;

				if (!StoresInstant(QueryHelper.GetDbDataType(value, mappingSchema))
					&& !AnswersADateTimeOffset(value, mappingSchema, withOffset: true))
				{
					return value;
				}

				// One that can answer either kind is left to .NET, unless SQL is required and reads both kinds right.
				return translationFlags.HasFlag(TranslationFlags.Sql) && CanReadMixedStorage(forShift, AnswersAnOutsideValue(value))
					? value
					: null;
			}

			return ToDateTimeOffsetFrame(translationContext, value);
		}

		Expression? TranslateDateTimeOffsetMember(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags, Sql.DateParts datepart)
		{
			var framed = FramedOperand(translationContext, memberExpression.Expression, translationFlags, out var frameError);
			if (framed == null)
				return frameError;

			var converted = TranslateDateTimeOffsetDatePart(translationContext, translationFlags, framed, datepart);
			if (converted == null)
				return null;

			//TODO: Why?
			if (datepart == Sql.DateParts.WeekDay)
				converted = translationContext.ExpressionFactory.Decrement(converted);

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		Expression? TranslateDateTimeTruncationToDate(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var placeholder = TranslateNoRequiredExpression(translationContext, memberExpression.Expression, translationFlags);
			if (placeholder == null)
				return null;

			var converted = TranslateDateTimeTruncationToDate(translationContext, placeholder.Sql, translationFlags);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		Expression? TranslateDateTimeOffsetTruncationToDate(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var framed = FramedOperand(translationContext, memberExpression.Expression, translationFlags, out var frameError);
			if (framed == null)
				return frameError;

			var converted = TranslateDateTimeOffsetTruncationToDate(translationContext, framed, translationFlags);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		/// <summary>
		/// <see cref="DateTimeOffset.DateTime"/> - the wall-clock reading the value shows in the frame it is read in.
		/// </summary>
		/// <remarks>
		/// Asked of the provider first, because on an offset-preserving one the frame is the identity and the value
		/// has to be cast down instead. Where the provider cannot express reading a wall clock out of an instant,
		/// that cast does not fail - it quietly answers the UTC reading instead of the value's own, which on SQLite
		/// turns 12:00+00:40 into 11:20. Declining leaves the member to .NET, which is right by construction.
		/// </remarks>
		Expression? TranslateDateTimeOffsetDateTime(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			// The value is read at its own offset, which names no zone.
			if (!translationContext.ProviderFlags.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.ToWallTime))
				return null;

			var framed = FramedOperand(translationContext, memberExpression.Expression, translationFlags, out var frameError);
			if (framed == null)
				return frameError;

			// A DateTimeOffset stored without an offset frames as itself, and the reader would then turn it into a
			// DateTime through the round trip's own conversion rather than through .DateTime.
			var type = QueryHelper.GetDbDataType(framed, translationContext.MappingSchema);
			if (type.SystemType.UnwrapNullableType() == typeof(DateTimeOffset) && !CarriesOffset(translationContext, framed))
				return null;

			// An instant the frame left as it is, on a provider that hands every one back at +00:00, already holds
			// this reading in its round trip, where .NET takes it with the Kind it promises - which the provider's
			// own DateTime reader need not keep. So a projection that does not need SQL leaves it to .NET.
			if (RoundTripsInUtc && !translationFlags.HasFlag(TranslationFlags.Sql) && type.SystemType.UnwrapNullableType() == typeof(DateTimeOffset))
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, AsWallClock(translationContext, framed), memberExpression);
		}

		/// <summary>
		/// The offset the value carries, in minutes - the shape both dialects that can answer it produce.
		/// </summary>
		/// <remarks>
		/// Unlike a component, this reads the value rather than a wall clock in some frame, so the operand is
		/// translated as it stands. Where the operand is itself a conversion the answer follows for free: the offset
		/// of a value converted to a zone is that zone's, which is what the provider reads off the converted value.
		/// </remarks>
		ISqlExpression? OffsetInMinutes(ITranslationContext translationContext, Expression? operand, TranslationFlags translationFlags)
		{
			var placeholder = TranslateNoRequiredExpression(translationContext, operand, translationFlags);
			if (placeholder == null || !CarriesOffset(translationContext, placeholder.Sql))
				return null;

			return TranslateDateTimeOffsetOffsetMinutes(translationContext, placeholder.Sql);
		}

#if NET8_0_OR_GREATER
		/// <summary>
		/// <see cref="DateTimeOffset.TotalOffsetMinutes"/>.
		/// </summary>
		Expression? TranslateDateTimeOffsetTotalOffsetMinutes(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var minutes = OffsetInMinutes(translationContext, memberExpression.Expression, translationFlags);
			if (minutes == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, minutes, memberExpression);
		}
#endif

		/// <summary>
		/// <see cref="DateTimeOffset.Offset"/>.
		/// </summary>
		/// <remarks>
		/// A <see cref="TimeSpan"/> is carried as a tick count rather than as a time-of-day, which is what lets the
		/// answer be negative - half the offsets in use are.
		/// </remarks>
		Expression? TranslateDateTimeOffsetOffset(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var minutes = OffsetInMinutes(translationContext, memberExpression.Expression, translationFlags);
			if (minutes == null)
				return null;

			var factory  = translationContext.ExpressionFactory;
			var longType = factory.GetDbDataType(typeof(long));
			var spanType = factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Int64);

			// The cast is what keeps the multiplication out of 32 bits. Minutes come back as an int, and a dialect
			// with a fixed int width multiplies in that width whatever the expression is declared to be - SQL Server
			// answers "arithmetic overflow converting expression to data type int" rather than a wrong number.
			var ticks = factory.Multiply(
				spanType,
				factory.Cast(minutes, longType),
				factory.Value(longType, TimeSpan.TicksPerMinute));

			// An interval node, as the other TimeSpan producers make: a comparison then sends a captured TimeSpan as
			// ticks too, instead of the provider's own TimeSpan type.
			return translationContext.CreatePlaceholder(
				translationContext.CurrentSelectQuery,
				new SqlIntervalExpression(ticks, spanType, SqlIntervalType.ClrTimeSpan),
				memberExpression);
		}

		/// <summary>
		/// <c>new DateTimeOffset(DateTime, TimeSpan)</c> - a wall clock understood as being at that offset.
		/// </summary>
		/// <remarks>
		/// This is <see cref="SqlTimeZoneConversionKind.AttachZone"/> with an offset where a zone name usually goes,
		/// so it carries the same constraint as <see cref="DateTimeOffset.ToOffset(TimeSpan)"/>: no dialect takes a
		/// fixed offset as a bind, and spelling a bound one into the SQL would let the query cache serve one offset's
		/// statement for another. Demoting the parameter is what prevents that - see <see cref="ZoneOperand"/>.
		/// </remarks>
		Expression? TranslateDateTimeOffsetConstructor(ITranslationContext translationContext, Expression expression, TranslationFlags translationFlags)
		{
			if (expression is not NewExpression { Arguments.Count: 2 } newExpression)
				return null;

			if (translationContext.CanBeEvaluatedOnClient(newExpression.Arguments[0]) && translationContext.CanBeEvaluatedOnClient(newExpression.Arguments[1]))
				return null;

			// No offset survives a round trip here, so the value is left to .NET, as it always was.
			if (RoundTripsInUtc)
				return null;

			if (!translationContext.ProviderFlags.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.AttachZone))
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(newExpression.Arguments[0], out var dateTime))
				return null;

			if (!translationContext.TranslateToSqlExpression(newExpression.Arguments[1], out var offset))
				return null;

			switch (offset)
			{
				case SqlValue { Value: TimeSpan }:
					break;

				case SqlParameter parameter:
					offset = parameter.WithIsQueryParameter(false);
					break;

				default:
					return null;
			}

			var factory = translationContext.ExpressionFactory;

			var converted = new SqlTimeZoneConversionExpression(
				dateTime,
				offset,
				SqlTimeZoneConversionKind.AttachZone,
				factory.GetDbDataType(typeof(DateTimeOffset)));

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, expression);
		}

		/// <summary>
		/// <see cref="DateTimeOffset.ToUniversalTime()"/> - the same instant, carrying a zero offset.
		/// </summary>
		Expression? TranslateDateTimeOffsetToUniversalTime(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var instant = InstantFromOperand(translationContext, methodCall.Object, translationFlags);
			if (instant == null)
				return null;

			// A provider that hands every DateTimeOffset back at +00:00 has already done this, so asking it to
			// convert would emit an operator with nothing to do - and on most such providers there is no operator.
			if (RoundTripsInUtc)
				return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, instant, methodCall);

			if (!translationContext.ProviderFlags.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.ConvertZone))
				return null;

			var factory = translationContext.ExpressionFactory;

			var converted = new SqlTimeZoneConversionExpression(
				instant,
				factory.Value("UTC"),
				SqlTimeZoneConversionKind.ConvertZone,
				factory.GetDbDataType(typeof(DateTimeOffset)));

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

		/// <summary>
		/// <see cref="DateTimeOffset.ToOffset(TimeSpan)"/> - the same instant, carrying the offset asked for.
		/// </summary>
		/// <remarks>
		/// The offset has to be settled here rather than left as a bind: no dialect takes a fixed offset the way it
		/// takes a zone name, so the lowering spells it out, and spelling out a bound value would bake one offset
		/// into SQL the query cache then serves for another. Demoting the parameter is what prevents that - see
		/// <see cref="ZoneOperand"/>.
		/// </remarks>
		Expression? TranslateDateTimeOffsetToOffset(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!translationContext.ProviderFlags.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.ConvertZone))
				return null;

			var instant = InstantFromOperand(translationContext, methodCall.Object, translationFlags);
			if (instant == null)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0].UnwrapConvert(), out var offset, out _))
				return null;

			switch (offset)
			{
				case SqlValue { Value: TimeSpan }:
					break;

				case SqlParameter parameter:
					offset = parameter.WithIsQueryParameter(false);
					break;

				// Anything the offset cannot be read off - a column, an expression - leaves nothing to spell.
				default:
					return null;
			}

			var factory = translationContext.ExpressionFactory;

			var converted = new SqlTimeZoneConversionExpression(
				instant,
				offset,
				SqlTimeZoneConversionKind.ConvertZone,
				factory.GetDbDataType(typeof(DateTimeOffset)));

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

		/// <summary>
		/// <see cref="DateTimeOffset.UtcDateTime"/> - the wall-clock reading the value shows in UTC.
		/// </summary>
		/// <remarks>
		/// The zone is named by the member itself, so the provider's default reading frame never applies here and
		/// the answer is the same on every provider - which is the point: unlike a component, this member means one
		/// thing regardless of how the value round-trips.
		/// </remarks>
		Expression? TranslateDateTimeOffsetUtcDateTime(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			if (!translationContext.ProviderFlags.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.ToWallTime))
				return null;

			var instant = InstantFromOperand(translationContext, memberExpression.Expression, translationFlags);
			if (instant == null)
				return null;

			var factory = translationContext.ExpressionFactory;

			var converted = new SqlTimeZoneConversionExpression(
				instant,
				factory.Value("UTC"),
				SqlTimeZoneConversionKind.ToWallTime,
				WallClockType(translationContext));

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		Expression? TranslateDateTimeTruncationToTime(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var placeholder = TranslateNoRequiredExpression(translationContext, memberExpression.Expression, translationFlags);
			if (placeholder == null)
				return null;

			var converted = TranslateDateTimeTruncationToTime(translationContext, placeholder.Sql, translationFlags);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		Expression? TranslateDateTimeOffsetTruncationToTime(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var framed = FramedOperand(translationContext, memberExpression.Expression, translationFlags, out var frameError);
			if (framed == null)
				return frameError;

			var converted = TranslateDateTimeOffsetTruncationToTime(translationContext, framed, translationFlags);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		Expression? TranslateDateTimeSqlDatepart(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!translationContext.TryEvaluate<Sql.DateParts>(methodCall.Arguments[0], out var datePart))
				return null;

			var dateExpr = translationContext.Translate(methodCall.Arguments[1]);

			if (dateExpr is not SqlPlaceholderExpression datePlaceholder)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var converted = TranslateDateTimeDatePart(translationContext, translationFlags, datePlaceholder.Sql, datePart);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

		Expression? TranslateDateTimeOffsetSqlDatepart(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!translationContext.TryEvaluate<Sql.DateParts>(methodCall.Arguments[0], out var datePart))
				return null;

			var framed = FrameFromZonedOperand(translationContext, methodCall.Arguments[1], out _, out _);

			if (framed == null)
			{
				var dateExpr = translationContext.Translate(methodCall.Arguments[1]);

				if (dateExpr is not SqlPlaceholderExpression datePlaceholder)
					return null;

				framed = DateTimeOffsetFrame(translationContext, datePlaceholder.Sql, methodCall.Arguments[1], translationFlags, forShift: false, out _, out _, out var frameError);
				if (framed == null)
					return frameError;
			}

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var converted = TranslateDateTimeOffsetDatePart(translationContext, translationFlags, framed, datePart);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

		// In a projection the client calculates with a parameter of a compiled query itself, and adds what can hold a fraction:
		// many a server counts whole units, and rounds where .NET truncates.
		static bool IsLeftToClient(Expression amount, TranslationFlags translationFlags)
		{
			return translationFlags is not TranslationFlags.Sql
				&& (amount.Unwrap() is CompiledParameterExpression || CanBeFraction(amount));
		}

		/// <summary>
		/// Whether the provider adds a fraction of a unit to a date. Most count whole units only.
		/// </summary>
		protected virtual bool AddsFractionOfUnit => false;

		// Whether the amount can hold a fraction. Of a constant the value says so, of another amount its type.
		static bool CanBeFraction(Expression amount)
		{
			amount = amount.UnwrapConvert();

			return amount is ConstantExpression { Value: double constant }
				? constant != Math.Truncate(constant)
				: !amount.Type.IsIntegerType;
		}

		/// <summary>
		/// A date shifted by an amount that can hold a fraction, which a provider that counts whole units would drop. It is counted
		/// in ticks, as a duration is.
		/// </summary>
		/// <returns><see langword="null"/> where the provider adds the amount itself, or has no shift by a duration.</returns>
		ISqlExpression? TranslateFractionShift(
			ITranslationContext translationContext,
			ISqlExpression      temporal,
			Expression          amount,
			Type                temporalType,
			TranslationFlags    translationFlags,
			Sql.DateParts       datepart)
		{
			if (AddsFractionOfUnit || !CanBeFraction(amount) || !CanShiftByInterval(translationContext, temporalType))
				return null;

			long ticksPerUnit;

			switch (datepart)
			{
				case Sql.DateParts.Week       : ticksPerUnit = TimeSpan.TicksPerDay * 7;     break;
				case Sql.DateParts.Day        : ticksPerUnit = TimeSpan.TicksPerDay;         break;
				case Sql.DateParts.Hour       : ticksPerUnit = TimeSpan.TicksPerHour;        break;
				case Sql.DateParts.Minute     : ticksPerUnit = TimeSpan.TicksPerMinute;      break;
				case Sql.DateParts.Second     : ticksPerUnit = TimeSpan.TicksPerSecond;      break;
				case Sql.DateParts.Millisecond: ticksPerUnit = TimeSpan.TicksPerMillisecond; break;
				default                       : return null;
			}

			var ticks = TranslateNoRequiredExpression(
				translationContext,
				Expression.Convert(
					Expression.Multiply(amount, Expression.Constant((double)ticksPerUnit, amount.Type)),
					amount.Type.IsNullableType ? typeof(long?) : typeof(long)),
				translationFlags,
				false);

			if (ticks == null)
				return null;

			var factory = translationContext.ExpressionFactory;

			return new SqlTemporalArithmeticExpression(
				temporal,
				factory.Cast(ticks.Sql, factory.GetDbDataType(typeof(long)), true),
				false,
				factory.GetDbDataType(temporalType));
		}

		Expression? TranslateDateTimeAddMember(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, Sql.DateParts datepart)
		{
			if (methodCall.Object != null && translationContext.CanBeEvaluatedOnClient(methodCall.Object) && translationContext.CanBeEvaluatedOnClient(methodCall.Arguments[0]))
				return null;

			if (IsLeftToClient(methodCall.Arguments[0], translationFlags))
				return methodCall;

			var datePlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Object, translationFlags, false);
			if (datePlaceholder == null)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (TranslateFractionShift(translationContext, datePlaceholder.Sql, methodCall.Arguments[0], methodCall.Type, translationFlags, datepart) is { } shifted)
				return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, shifted, methodCall);

			var incrementPlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Arguments[0].UnwrapConvert(), translationFlags, false);
			if (incrementPlaceholder == null)
				return null;

			// Can be evaluated on client side
			if (datePlaceholder.Sql is SqlParameter && incrementPlaceholder.Sql is SqlParameter)
				return null;

			var converted = TranslateDateTimeDateAdd(translationContext, translationFlags, datePlaceholder.Sql, incrementPlaceholder.Sql, datepart);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

		Expression? TranslateDateTimeOffsetAddMember(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, Sql.DateParts datepart)
		{
			if (methodCall.Object != null && translationContext.CanBeEvaluatedOnClient(methodCall.Object) && translationContext.CanBeEvaluatedOnClient(methodCall.Arguments[0]))
				return null;

			return TranslateDateTimeOffsetShift(translationContext, methodCall, methodCall.Object, methodCall.Arguments[0], translationFlags, datepart);
		}

		Expression? TranslateDateTimeOffsetShift(
			ITranslationContext  translationContext,
			MethodCallExpression methodCall,
			Expression?          date,
			Expression           amount,
			TranslationFlags     translationFlags,
			Sql.DateParts        datepart)
		{
			var framed   = FrameFromZonedOperand(translationContext, date, out var zone, out var zoned);
			var original = framed;

			SqlErrorExpression? frameError = null;

			if (framed == null && TranslateNoRequiredExpression(translationContext, date, translationFlags, false) is { } datePlaceholder)
			{
				original = datePlaceholder.Sql;
				framed   = DateTimeOffsetFrame(translationContext, original, date, translationFlags, forShift: true, out zone, out zoned, out frameError);
			}

			var isServerShift = HasZoneOnServerOnly(translationContext, date, zone);

			if (!isServerShift && IsLeftToClient(amount, translationFlags))
				return methodCall;

			if (framed == null)
				return frameError;

			using var descriptorScope  = translationContext.UsingColumnDescriptor(null);
			using var calculationScope = isServerShift ? translationContext.UsingServerCalculation() : null;

			if (isServerShift)
				translationFlags = TranslationFlags.Sql;

			// The shift happens inside the reading frame - .NET adds to the local reading and keeps the offset - and
			// the result is put back into an offset-carrying frame afterwards, so the zone travels with the value
			// and a component read later sees it. Read in a zone, the date is a wall clock without an offset.
			var shiftedType = QueryHelper.GetDbDataType(framed, translationContext.MappingSchema).SystemType.UnwrapNullableType() == typeof(DateTime)
				? typeof(DateTime)
				: methodCall.Type;

			var converted = TranslateFractionShift(translationContext, framed, amount, shiftedType, translationFlags, datepart);

			if (converted == null)
			{
				var incrementPlaceholder = TranslateNoRequiredExpression(translationContext, amount.UnwrapConvert(), translationFlags, false);
				if (incrementPlaceholder == null)
					return null;

				// Can be evaluated on client side - unless the operand is a zone conversion, which is server-side only.
				if (zoned == null && original is SqlParameter && incrementPlaceholder.Sql is SqlParameter)
					return null;

				converted = TranslateDateTimeOffsetDateAdd(translationContext, translationFlags, framed, incrementPlaceholder.Sql, datepart);
			}

			if (converted == null)
				return null;

			converted = UnframeDateTimeOffset(translationContext, original!, converted, zone, zoned);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

#if NET8_0_OR_GREATER
		Expression? TranslateDateOnlyAddMember(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, Sql.DateParts datepart)
		{
			if (IsLeftToClient(methodCall.Arguments[0], translationFlags))
				return methodCall;

			var datePlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Object, translationFlags, false);
			if (datePlaceholder == null)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var incrementPlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Arguments[0].UnwrapConvert(), translationFlags, false);
			if (incrementPlaceholder == null)
				return null;

			// Can be evaluated on client side
			if (datePlaceholder.Sql is SqlParameter && incrementPlaceholder.Sql is SqlParameter)
				return null;

			var converted = TranslateDateOnlyDateAdd(translationContext, translationFlags, datePlaceholder.Sql, incrementPlaceholder.Sql, datepart);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}
#endif

		Expression? TranslateDateTimeDateAdd(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!translationContext.TryEvaluate<Sql.DateParts>(methodCall.Arguments[0], out var datepart))
				return null;

			if (IsLeftToClient(methodCall.Arguments[1], translationFlags))
				return methodCall;

			var datePlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Arguments[2].UnwrapConvert(), translationFlags, false);
			if (datePlaceholder == null)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (TranslateFractionShift(translationContext, datePlaceholder.Sql, methodCall.Arguments[1], methodCall.Type, translationFlags, datepart) is { } shifted)
				return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, shifted, methodCall);

			var incrementPlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Arguments[1].UnwrapConvert(), translationFlags, false);
			if (incrementPlaceholder == null)
				return null;

			// Can be evaluated on client side
			if (datePlaceholder.Sql is SqlParameter && incrementPlaceholder.Sql is SqlParameter)
				return null;

			var converted = TranslateDateTimeDateAdd(translationContext, translationFlags, datePlaceholder.Sql, incrementPlaceholder.Sql, datepart);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

		Expression? TranslateDateTimeOffsetDateAdd(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!translationContext.TryEvaluate<Sql.DateParts>(methodCall.Arguments[0], out var datepart))
				return null;

			return TranslateDateTimeOffsetShift(translationContext, methodCall, methodCall.Arguments[2].UnwrapConvert(), methodCall.Arguments[1], translationFlags, datepart);
		}

#if SUPPORTS_DATEONLY
		Expression? TranslateDateOnlyConstructor(ITranslationContext translationContext, Expression expression, TranslationFlags translationFlags)
		{
			if (expression is not NewExpression newExpression)
				return null;

			if (newExpression.Arguments.Count < 3)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(newExpression.Arguments[0], out var year)  ||
			    !translationContext.TranslateToSqlExpression(newExpression.Arguments[1], out var month) ||
			    !translationContext.TranslateToSqlExpression(newExpression.Arguments[2], out var day))
			{
				return null;
			}

			var makeExpression = TranslateMakeDateOnly(translationContext, translationContext.ExpressionFactory.GetDbDataType(expression.Type), year, month, day);

			if (makeExpression == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, makeExpression, newExpression);
		}

		Expression? TranslateMakeDateOnlyMethod(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (methodCall.Arguments.Count < 3)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0].UnwrapConvert(), out var year)   ||
			    !translationContext.TranslateToSqlExpression(methodCall.Arguments[1].UnwrapConvert(), out var month)  ||
			    !translationContext.TranslateToSqlExpression(methodCall.Arguments[2].UnwrapConvert(), out var day)    )
			{
				return null;
			}

			var makeExpression = TranslateMakeDateOnly(translationContext, translationContext.ExpressionFactory.GetDbDataType(methodCall.Type), year, month, day);

			if (makeExpression == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, makeExpression, methodCall);
		}

		Expression? TranslateDateOnlyMember(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags, Sql.DateParts datepart)
		{
			var placeholder = TranslateNoRequiredExpression(translationContext, memberExpression.Expression, translationFlags);
			if (placeholder == null)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var converted = TranslateDateOnlyDatePart(translationContext, translationFlags, placeholder.Sql, datepart);
			if (converted == null)
				return null;

			//TODO: Why?
			if (datepart == Sql.DateParts.WeekDay)
				converted = translationContext.ExpressionFactory.Decrement(converted);

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, memberExpression);
		}

		Expression? TranslateDateOnlySqlDatepart(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!translationContext.TryEvaluate<Sql.DateParts>(methodCall.Arguments[0], out var datePart))
				return null;

			var dateExpr = translationContext.Translate(methodCall.Arguments[1]);

			if (dateExpr is not SqlPlaceholderExpression datePlaceholder)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var converted = TranslateDateOnlyDatePart(translationContext, translationFlags, datePlaceholder.Sql, datePart);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}

		Expression? TranslateDateOnlyDateAdd(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!translationContext.TryEvaluate<Sql.DateParts>(methodCall.Arguments[0], out var datepart))
				return null;

			// The .NET method adds no part shorter than a day to a date without a time, while many a server does.
			var isServerShift = datepart is not (Sql.DateParts.Year or Sql.DateParts.Quarter or Sql.DateParts.Month or Sql.DateParts.Week or Sql.DateParts.Day);

			if (!isServerShift && IsLeftToClient(methodCall.Arguments[1], translationFlags))
				return methodCall;

			using var calculationScope = isServerShift ? translationContext.UsingServerCalculation() : null;

			if (isServerShift)
				translationFlags = TranslationFlags.Sql;

			var datePlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Arguments[2].UnwrapConvert(), translationFlags, false);
			if (datePlaceholder == null)
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(null);

			var incrementPlaceholder = TranslateNoRequiredExpression(translationContext, methodCall.Arguments[1].UnwrapConvert(), translationFlags, false);
			if (incrementPlaceholder == null)
				return null;

			// Can be evaluated on client side
			if (datePlaceholder.Sql is SqlParameter && incrementPlaceholder.Sql is SqlParameter)
				return null;

			var converted = TranslateDateOnlyDateAdd(translationContext, translationFlags, datePlaceholder.Sql, incrementPlaceholder.Sql, datepart);
			if (converted == null)
				return null;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, converted, methodCall);
		}
#endif

		Expression? TranslateServerNow(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var translated = TranslateServerNow(translationContext, translationFlags);
			if (translated == null)
				return SqlErrorExpression.EnsureError(memberExpression);
			return translationContext.CreatePlaceholder(translated, memberExpression);
		}

		Expression? TranslateNow(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var translated = TranslateNow(translationContext, translationFlags);
			if (translated == null)
				return null;
			return translationContext.CreatePlaceholder(translated, memberExpression);
		}

		Expression? TranslateUtcNow(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var translated = TranslateUtcNow(translationContext, translationFlags);
			if (translated == null)
				return null;
			return translationContext.CreatePlaceholder(translated, memberExpression);
		}

		Expression? TranslateZonedNow(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var dbType = translationContext.CurrentColumnDescriptor?.GetDbDataType(true) ?? translationContext.ExpressionFactory.GetDbDataType(memberExpression.Type);

			var translated = TranslateZonedNow(translationContext, dbType, translationFlags);
			if (translated == null)
				return null;
			return translationContext.CreatePlaceholder(translated, memberExpression);
		}

		Expression? TranslateZonedUtcNow(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
		{
			var dbType = translationContext.CurrentColumnDescriptor?.GetDbDataType(true) ?? translationContext.ExpressionFactory.GetDbDataType(memberExpression.Type);

			var translated = TranslateZonedUtcNow(translationContext, dbType, translationFlags);
			if (translated == null)
				return null;
			return translationContext.CreatePlaceholder(translated, memberExpression);
		}

		#region Methods to override

		protected virtual ISqlExpression? TranslateDateTimeDatePart(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, Sql.DateParts datepart)
		{
			return null;
		}

		/// <summary>
		/// Translates a date part of a <see cref="DateTimeOffset"/>. The operand arrives already brought into the
		/// reading frame, so this is the plain date-part translation over a value that is now in the right frame.
		/// </summary>
		/// <remarks>
		/// Delegating by default is what let fifteen providers drop an override that did exactly this and nothing
		/// else. A provider whose offset-carrying type needs different SQL from its plain one still overrides.
		/// </remarks>
		protected virtual ISqlExpression? TranslateDateTimeOffsetDatePart(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, Sql.DateParts datepart)
		{
			return TranslateDateTimeDatePart(translationContext, translationFlag, dateTimeExpression, datepart);
		}

		protected virtual ISqlExpression? TranslateDateOnlyDatePart(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, Sql.DateParts datepart)
		{
			return TranslateDateTimeDatePart(translationContext, translationFlag, dateTimeExpression, datepart);
		}

		protected virtual ISqlExpression? TranslateDateTimeDateAdd(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, ISqlExpression increment, Sql.DateParts datepart)
		{
			return null;
		}

		protected virtual ISqlExpression? TranslateDateTimeOffsetDateAdd(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, ISqlExpression increment, Sql.DateParts datepart)
		{
			return TranslateDateTimeDateAdd(translationContext, translationFlag, dateTimeExpression, increment, datepart);
		}

		protected virtual ISqlExpression? TranslateDateOnlyDateAdd(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, ISqlExpression increment, Sql.DateParts datepart)
		{
			return TranslateDateTimeDateAdd(translationContext, translationFlag, dateTimeExpression, increment, datepart);
		}

		protected virtual ISqlExpression? TranslateDateTimeTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
		{
			return null;
		}

		/// <summary>
		/// Truncates a <see cref="DateTimeOffset"/> to its date. The operand arrives already brought into the reading
		/// frame, so this is the plain truncation over a value that is now in the right frame.
		/// </summary>
		/// <remarks>
		/// Delegating by default un-strands the member: it was registered but answered <see langword="null"/> on
		/// every provider except three, so <c>dto.Date</c> fell back to .NET on the other twelve even where the
		/// plain-<see cref="DateTime"/> truncation was implemented and correct.
		/// </remarks>
		protected virtual ISqlExpression? TranslateDateTimeOffsetTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
		{
			return TranslateDateTimeTruncationToDate(translationContext, dateExpression, translationFlags);
		}

		protected virtual ISqlExpression? TranslateDateTimeTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			var cast    = factory.Cast(dateExpression, factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Time), true);

			return cast;
		}

		/// <summary>
		/// Truncates a <see cref="DateTimeOffset"/> to its time of day. The operand arrives already brought into the
		/// reading frame, so this is the plain truncation over a value that is now in the right frame.
		/// </summary>
		/// <remarks>
		/// Delegating rather than repeating the base <see cref="DateTime"/> body is what makes the member work where
		/// a bare cast to <c>time</c> does not: Oracle answers <c>ORA-50031 unsupported column datatype</c> for one,
		/// and six providers implement the plain truncation without implementing this one.
		/// </remarks>
		protected virtual ISqlExpression? TranslateDateTimeOffsetTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
		{
			return TranslateDateTimeTruncationToTime(translationContext, dateExpression, translationFlags);
		}

		/// <summary>
		/// The offset a <see cref="DateTimeOffset"/> expression carries, in minutes, signed.
		/// </summary>
		/// <remarks>
		/// Declining is the right answer wherever the provider cannot read an offset off a value, including where it
		/// discards the offset on write: there the value comes back at <c>+00:00</c> and .NET computes the zero from
		/// it exactly, so falling back loses nothing and needs no provider to say so.
		/// </remarks>
		protected virtual ISqlExpression? TranslateDateTimeOffsetOffsetMinutes(ITranslationContext translationContext, ISqlExpression value)
		{
			return null;
		}

		/// <summary>
		/// Whether every <see cref="DateTimeOffset"/> this provider hands back carries a zero offset - because it
		/// discards the original one on write, or because its reader drops the one the stored value keeps.
		/// </summary>
		/// <remarks>
		/// Distinct from being able to lower a conversion, and not derivable from it. A provider can preserve the
		/// stored offset while having no way to convert one - SQLite's shape - and on such a provider a conversion
		/// to UTC is a real operation that has to be refused rather than dropped. Where this is
		/// <see langword="true"/>, converting to UTC is instead the identity, because the value is already there.
		/// </remarks>
		protected virtual bool RoundTripsInUtc => false;

		/// <summary>
		/// Rewrites a <see cref="DateTimeOffset"/> expression into the frame this provider's own date functions have
		/// to read it in, so that a component agrees with what the CLR computes on the value as this provider round-
		/// trips it.
		/// </summary>
		/// <remarks>
		/// Identity by default, which is the conservative answer: a provider whose date functions already read the
		/// same frame its reader materialises has nothing to convert and emits nothing. Only a provider with evidence
		/// that the two disagree - one that normalises to UTC on write, or whose <c>EXTRACT</c> answers in UTC over a
		/// stored offset - overrides this.
		/// </remarks>
		protected virtual ISqlExpression? ToDateTimeOffsetFrame(ITranslationContext translationContext, ISqlExpression value)
		{
			return value;
		}

		/// <summary>
		/// Whether SQL reads a value right as it stands when the value can answer both a <see cref="DateTimeOffset"/>
		/// stored with an offset and one stored without, as a COALESCE or a CASE over two such columns does.
		/// </summary>
		/// <param name="forShift">
		/// The value is shifted rather than read for a component, so the result is a <see cref="DateTimeOffset"/>.
		/// </param>
		/// <param name="outsideValue">
		/// The value can also answer one that is not a stored column, such as a captured value.
		/// </param>
		/// <remarks>
		/// Never by default. A provider that overrides <see cref="ToDateTimeOffsetFrame"/> has to keep that, since the
		/// frame is right for one kind only.
		/// </remarks>
		protected virtual bool CanReadMixedStorage(bool forShift, bool outsideValue) => false;

		/// <summary>
		/// The inverse of <see cref="ToDateTimeOffsetFrame"/>, for an operation whose own result is a
		/// <see cref="DateTimeOffset"/>: puts a value computed inside the reading frame back into an offset-carrying
		/// one.
		/// </summary>
		/// <param name="original">
		/// The operand before framing. An offset-preserving provider needs it, because the offset to restore is the
		/// one that operand carries and nothing else in the expression says what it is.
		/// </param>
		/// <remarks>
		/// Identity by default, paired with the identity default of <see cref="ToDateTimeOffsetFrame"/> - a provider
		/// that did not leave its own frame has nothing to come back from.
		/// </remarks>
		protected virtual ISqlExpression? FromDateTimeOffsetFrame(ITranslationContext translationContext, ISqlExpression original, ISqlExpression framed, DbDataType resultType)
		{
			return framed;
		}

		/// <summary>
		/// Puts a value computed inside a named zone's reading frame back into an offset-carrying one, with the offset
		/// <paramref name="zoned"/> has in that zone - the offset a .NET <see cref="DateTimeOffset"/> keeps through
		/// the arithmetic.
		/// </summary>
		/// <param name="zoned">
		/// The source as a conversion into the zone: <see cref="SqlTimeZoneConversionKind.ConvertZone"/> of an
		/// instant, or <see cref="SqlTimeZoneConversionKind.AttachZone"/> of a wall clock.
		/// </param>
		/// <remarks>
		/// Declines by default: each dialect spells "the offset this value has" differently, and re-attaching the
		/// zone by name instead resolves the offset at the shifted wall clock.
		/// </remarks>
		protected virtual ISqlExpression? FromNamedZoneFrame(ITranslationContext translationContext, SqlTimeZoneConversionExpression zoned, ISqlExpression framed, DbDataType resultType)
		{
			return null;
		}

		protected virtual ISqlExpression? TranslateServerNow(ITranslationContext translationContext, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			var currentTimeStamp = factory.NotNullExpression(factory.GetDbDataType(typeof(DateTime)), "CURRENT_TIMESTAMP");
			return currentTimeStamp;
		}

		protected virtual ISqlExpression? TranslateNow(ITranslationContext translationContext, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			var currentTimeStamp = factory.NotNullExpression(factory.GetDbDataType(typeof(DateTime)), "CURRENT_TIMESTAMP");
			return currentTimeStamp;
		}

		protected virtual ISqlExpression? TranslateUtcNow(ITranslationContext translationContext, TranslationFlags translationFlags)
		{
			return null;
		}

		protected virtual ISqlExpression? TranslateZonedNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
		{
			// Most RDBMS don't have a mapping for DateTimeOffset
			return TranslateNow(translationContext, translationFlags);
		}

		protected virtual ISqlExpression? TranslateZonedUtcNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
		{
			// Most RDBMS don't have a mapping for DateTimeOffset
			return TranslateUtcNow(translationContext, translationFlags);
		}

		protected virtual ISqlExpression? TranslateMakeDateTime(
			ITranslationContext translationContext,
			DbDataType          resulType,
			ISqlExpression      year,
			ISqlExpression      month,
			ISqlExpression      day,
			ISqlExpression?     hour,
			ISqlExpression?     minute,
			ISqlExpression?     second,
			ISqlExpression?     millisecond)
		{
			return null;
		}

		protected virtual ISqlExpression? TranslateMakeDateOnly(
			ITranslationContext translationContext,
			DbDataType          resulType,
			ISqlExpression      year,
			ISqlExpression      month,
			ISqlExpression      day)
		{
			return TranslateMakeDateTime(translationContext, resulType, year, month, day, null, null, null, null);
		}

		#endregion

	}
}
