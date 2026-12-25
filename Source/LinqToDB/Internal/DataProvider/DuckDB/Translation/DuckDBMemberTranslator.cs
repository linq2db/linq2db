using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Common;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.DuckDB.Translation
{
	public class DuckDBMemberTranslator : ProviderMemberTranslatorDefault
	{
		protected override IMemberTranslator  CreateSqlTypesTranslator()             => new SqlTypesTranslation();
		protected override IMemberTranslator  CreateDateMemberTranslator()           => new DateFunctionsTranslator();
		protected override IMemberTranslator  CreateStringMemberTranslator()         => new StringMemberTranslator();
		protected override IMemberTranslator  CreateMathMemberTranslator()           => new DuckDBMathMemberTranslator();
		protected override IMemberTranslator? CreateWindowFunctionsMemberTranslator() => new DuckDBWindowFunctionsMemberTranslator();

		protected class DuckDBMathMemberTranslator : MathMemberTranslatorBase
		{
			protected override ISqlExpression? TranslateRoundToEven(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
			{
				var factory   = translationContext.ExpressionFactory;
				var valueType = factory.GetDbDataType(value);

				if (precision is not (null or SqlValue { Value: 0 }) || valueType.SystemType.UnwrapNullableType() != typeof(decimal))
					return base.TranslateRoundToEven(translationContext, methodCall, value, precision);

				// The base form's value * 0.5 overflows a DECIMAL(18), and round_even returns a DOUBLE.
				ISqlExpression Floor() => factory.Function(valueType, "FLOOR", value);

				var isMidpoint = factory.Equal(factory.Sub(valueType, value, Floor()), factory.Value(valueType, 0.5m));

				var evenNeighbour = factory.Condition(
					factory.Equal(factory.Mod(Floor(), factory.Value(2)), factory.Value(0)),
					Floor(),
					factory.Add(valueType, Floor(), factory.Value(valueType, 1m)));

				var nearest = factory.Function(valueType, "ROUND", ParametersNullabilityType.SameAsFirstParameter, value, factory.Value(0));

				return factory.Condition(isMidpoint, evenNeighbour, nearest);
			}

			protected override ISqlExpression? TranslateTruncate(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value)
			{
				var factory = translationContext.ExpressionFactory;

				return factory.Function(factory.GetDbDataType(methodCall.Type), "Trunc", value);
			}
		}

		protected class DuckDBWindowFunctionsMemberTranslator : WindowFunctionsMemberTranslator
		{
			// DuckDB supports IGNORE NULLS for LEAD/LAG/FIRST_VALUE/LAST_VALUE/NTH_VALUE (modifier inside the
			// parentheses, after the last argument). It does not support NTH_VALUE FROM FIRST/LAST.
			protected override bool IsLeadLagNullTreatmentSupported => true;
			protected override bool IsValueNullTreatmentSupported   => true;
			// DuckDB natively supports FILTER (WHERE ...) on aggregate window functions, so emit it directly
			// rather than emulating via CASE WHEN.
			protected override bool IsWindowFilterSupported         => true;
			// DuckDB supports DISTINCT in window aggregates: e.g. SUM(DISTINCT x) OVER (...).
			protected override bool IsAggregateDistinctSupported    => true;
			// DuckDB supports FILTER (WHERE ...) on ordered-set aggregates (PERCENTILE_CONT/DISC WITHIN GROUP).
			protected override bool IsOrderedSetFilterSupported     => true;
			// DuckDB supports the full statistical/regression window-function set with standard SQL names.
			protected override bool IsVarianceSupported             => true;
			protected override bool IsVarianceBareSupported         => true;
			protected override bool IsCorrelationSupported          => true;
			protected override bool IsLinearRegressionSupported     => true;
			protected override bool IsMedianSupported               => true;
		}

		protected override ISqlExpression? TranslateNewGuidMethod(ITranslationContext translationContext, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			return factory.NonPureFunction(factory.GetDbDataType(typeof(Guid)), "uuid");
		}

		// uuidv7() requires DuckDB 1.3.0+. DuckDB has no version-dialect split in linq2db, so it is
		// emitted unconditionally (older DuckDB versions predate practical support).
		protected override ISqlExpression? TranslateNewGuid7Method(ITranslationContext translationContext, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			return factory.NonPureFunction(factory.GetDbDataType(typeof(Guid)), "uuidv7");
		}

		protected class SqlTypesTranslation : SqlTypesTranslationDefault
		{
			protected override Expression? ConvertMoney(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Decimal).WithPrecisionScale(19, 4));

			protected override Expression? ConvertSmallMoney(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Decimal).WithPrecisionScale(10, 4));

			protected override Expression? ConvertDateTime(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.DateTime2));

			protected override Expression? ConvertDateTime2(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.DateTime2));
		}

		protected class DateFunctionsTranslator : DateFunctionsTranslatorBase
		{
			protected override ISqlExpression? TranslateDateTimeDatePart(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, Sql.DateParts datepart)
			{
				var factory      = translationContext.ExpressionFactory;
				var intDataType  = factory.GetDbDataType(typeof(int));

				string? partStr;

				switch (datepart)
				{
					case Sql.DateParts.Year        : partStr = "year";      break;
					case Sql.DateParts.Quarter     : partStr = "quarter";   break;
					case Sql.DateParts.Month       : partStr = "month";     break;
					case Sql.DateParts.DayOfYear   : partStr = "dayofyear"; break;
					case Sql.DateParts.Day         : partStr = "day";       break;
					case Sql.DateParts.Week        : partStr = "week";      break;
					case Sql.DateParts.WeekDay     : partStr = "dow";       break;
					case Sql.DateParts.Hour        : partStr = "hour";      break;
					case Sql.DateParts.Minute      : partStr = "minute";    break;
					case Sql.DateParts.Second      : partStr = "second";    break;
					case Sql.DateParts.Millisecond :
					{
						// EXTRACT(millisecond FROM ...) returns total ms including seconds (e.g. 56789 for 56.789s)
						// Use modulo 1000 to get just the millisecond part
						var extractExpr = new SqlExpression(intDataType, "EXTRACT(millisecond FROM {0})", Precedence.Primary, dateTimeExpression);
						return factory.Mod(extractExpr, 1000);
					}
					default:
						return null;
				}

				var resultExpression = new SqlExpression(intDataType, $"EXTRACT({partStr} FROM {{0}})", Precedence.Primary, dateTimeExpression);

				return datepart switch
				{
					Sql.DateParts.WeekDay => factory.Increment(resultExpression),
					_                     => resultExpression,
				};
			}

			protected override ISqlExpression? TranslateDateTimeDateAdd(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, ISqlExpression increment, Sql.DateParts datepart)
			{
				var factory      = translationContext.ExpressionFactory;
				var intervalType = factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval);

				ISqlExpression ToInterval(ISqlExpression numberExpression, string intervalKind)
				{
					var intervalUnit = factory.NotNullExpression(intervalType, "Interval {0}", factory.Value(intervalKind));
					return factory.Multiply(intervalType, numberExpression, intervalUnit);
				}

				var intervalExpr = datepart switch
				{
					Sql.DateParts.Year        => ToInterval(increment, "1 Year"),
					Sql.DateParts.Quarter     => factory.Multiply(intervalType, ToInterval(increment, "1 Month"), 3),
					Sql.DateParts.Month       => ToInterval(increment, "1 Month"),
					Sql.DateParts.Week        => factory.Multiply(intervalType, ToInterval(increment, "1 Day"), 7),
					Sql.DateParts.Day         => ToInterval(increment, "1 Day"),
					Sql.DateParts.Hour        => ToInterval(increment, "1 Hour"),
					Sql.DateParts.Minute      => ToInterval(increment, "1 Minute"),
					Sql.DateParts.Second      => ToInterval(increment, "1 Second"),
					Sql.DateParts.Millisecond => ToInterval(increment, "1 Millisecond"),
					_                         => null,
				};

				if (intervalExpr == null)
					return null;

				return factory.Add(factory.GetDbDataType(dateTimeExpression), dateTimeExpression, intervalExpr);
			}

			protected override ISqlExpression? TranslateMakeDateTime(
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
				var factory        = translationContext.ExpressionFactory;
				var dateType       = resulType;
				var intDataType    = factory.GetDbDataType(typeof(int));
				var doubleDataType = factory.GetDbDataType(typeof(double));

				hour   = hour   == null ? factory.Value(intDataType, 0) : factory.Cast(hour, intDataType);
				minute = minute == null ? factory.Value(intDataType, 0) : factory.Cast(minute, intDataType);
				second = second == null ? factory.Value(doubleDataType, 0.0) : factory.Cast(second, doubleDataType);

				if (millisecond != null)
				{
					millisecond = factory.Cast(millisecond, doubleDataType);
					second      = factory.Add(doubleDataType, second, factory.Div(doubleDataType, millisecond, 1000));
				}

				return factory.Function(dateType, "make_timestamp", year, month, day, hour, minute, second);
			}

			protected override ISqlExpression? TranslateDateTimeTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory  = translationContext.ExpressionFactory;
				var dateType = factory.GetDbDataType(typeof(DateTime)).WithDataType(DataType.Date);

				return factory.Cast(dateExpression, dateType);
			}

			/// <summary>
			/// The same truncation brought back to a timestamp. Typed <c>DATE</c>, a parameter it is compared with is
			/// bound as a <c>DATE</c> too and loses its time of day, so an hour past midnight compares equal.
			/// </summary>
			protected override ISqlExpression? TranslateDateTimeOffsetTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory  = translationContext.ExpressionFactory;
				var dateType = factory.GetDbDataType(typeof(DateTime));

				return factory.Cast(factory.Cast(dateExpression, dateType.WithDataType(DataType.Date)), dateType.WithDataType(DataType.DateTime2), isMandatory: true);
			}

			protected override ISqlExpression? TranslateDateTimeTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory  = translationContext.ExpressionFactory;
				var timeType = factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Time);

				return factory.Cast(dateExpression, timeType);
			}

			protected override ISqlExpression? TranslateServerNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));

				// Use the now() function form rather than the CURRENT_TIMESTAMP keyword: DuckDB's
				// ON CONFLICT ... DO UPDATE SET binder parses the bare keyword as a column reference
				// (Binder Error: ... does not have a column named "CURRENT_TIMESTAMP"). now() is the
				// DuckDB-equivalent (TIMESTAMP WITH TIME ZONE) and binds correctly in every context.
				return factory.Function(dbDataType, "now");
			}

			protected override ISqlExpression? TranslateNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));
				// current_localtimestamp() function form, not the bare LOCALTIMESTAMP keyword: the keyword
				// is parsed as a column reference inside ON CONFLICT ... DO UPDATE SET. Returns a plain
				// TIMESTAMP (local time, no time zone), matching the LOCALTIMESTAMP keyword's semantics.
				return factory.Function(dbDataType, "current_localtimestamp");
			}

			protected override ISqlExpression? TranslateZonedNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				return factory.Function(dbDataType, "now");
			}

			protected override ISqlExpression? TranslateZonedUtcNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				// DuckDB does not store the original offset, so Now and UtcNow are the same instant. now() is a
				// TIMESTAMPTZ; an AT TIME ZONE 'UTC' here would hand back a zone-less wall clock declared as
				// DateTimeOffset, which the reading frame below would then convert a second time.
				return translationContext.ExpressionFactory.Function(dbDataType, "now");
			}

			/// <inheritdoc />
			protected override bool RoundTripsInUtc => true;

			protected override ISqlExpression? ToDateTimeOffsetFrame(ITranslationContext translationContext, ISqlExpression value)
			{
				var factory = translationContext.ExpressionFactory;

				return new SqlTimeZoneConversionExpression(
					value,
					factory.Value("UTC"),
					SqlTimeZoneConversionKind.ToWallTime,
					factory.GetDbDataType(typeof(DateTime)).WithDataType(DataType.DateTime2));
			}

			protected override ISqlExpression? FromDateTimeOffsetFrame(ITranslationContext translationContext, ISqlExpression original, ISqlExpression framed, DbDataType resultType)
			{
				var factory = translationContext.ExpressionFactory;

				return new SqlTimeZoneConversionExpression(
					framed,
					factory.Value("UTC"),
					SqlTimeZoneConversionKind.AttachZone,
					resultType);
			}

			/// <summary>
			/// Re-attaches the offset the source had in the zone as a fixed one, computed from the instant.
			/// </summary>
			/// <remarks>
			/// A fixed offset in the zone position keeps the next shift reading the same wall clock, as .NET does;
			/// <c>TIMESTAMPTZ</c> has no offset to carry, so the visitor lowers it into the instant.
			/// </remarks>
			protected override ISqlExpression? FromNamedZoneFrame(ITranslationContext translationContext, SqlTimeZoneConversionExpression zoned, ISqlExpression framed, DbDataType resultType)
			{
				var factory    = translationContext.ExpressionFactory;
				var wallType   = factory.GetDbDataType(typeof(DateTime)).WithDataType(DataType.DateTime2);
				var offsetType = factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval);

				// A ConvertZone is not lowered here; the instant it re-expresses is its operand.
				var source = zoned.Kind == SqlTimeZoneConversionKind.ConvertZone ? zoned.Value : zoned;

				var offset = factory.Expression(
					offsetType,
					Precedence.Primary,
					"({0} - {1})",
					new SqlTimeZoneConversionExpression(source, zoned.Zone,          SqlTimeZoneConversionKind.ToWallTime, wallType),
					new SqlTimeZoneConversionExpression(source, factory.Value("UTC"), SqlTimeZoneConversionKind.ToWallTime, wallType));

				return new SqlTimeZoneConversionExpression(framed, offset, SqlTimeZoneConversionKind.AttachZone, resultType);
			}
		}

		protected class StringMemberTranslator : StringMemberTranslatorBase
		{
			protected override Expression? TranslateStringJoin(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, bool nullValuesAsEmptyString, bool isNullableResult, bool withoutSeparator)
			{
				var builder = new AggregateFunctionBuilder()
					.ConfigureAggregate(c =>
					{
						c.TransformValue(ConvertOperandToString);

						if (withoutSeparator)
							c.HasSequenceIndex(0);
						else
							c.HasSequenceIndex(1).TranslateArguments(0);

						c.AllowOrderBy()
							.AllowFilter()
							.AllowDistinct()
							.AllowNotNullCheck(true)
							.OnBuildFunction(composer =>
							{
								var info = composer.BuildInfo;
								if (info.Value == null || (!withoutSeparator && info.Argument(0) == null))
									return;

								var factory   = info.Factory;
								var valueType = factory.GetDbDataType(info.Value);
								var separator = withoutSeparator
									? factory.Value(valueType, string.Empty)
									: info.Argument(0)!;

								var value = info.Value;
								if (!info.IsNullFiltered && nullValuesAsEmptyString)
									value = factory.Coalesce(value, factory.Value(valueType, string.Empty));

								if (info is { IsDistinct: true, OrderBySql.Length: > 0 })
								{
									if (info.OrderBySql.Any(o => o.expr != value))
									{
										composer.SetFallback(fc => fc
											.AllowDistinct(false)
											.AllowNotNullCheck(null)
										);
										return;
									}
								}

								var suffix = BuildAggregateNullsOrderBy(factory, info.OrderBySql, info.IsNullFiltered, translationContext.ProviderFlags.DefaultNullsOrdering);

								SqlSearchCondition? filterCondition = null;

								if (info is { FilterCondition.IsTrue: false })
									filterCondition = info.FilterCondition;

								var aggregateModifier = info.IsDistinct ? Sql.AggregateModifier.Distinct : Sql.AggregateModifier.None;

								var fn = factory.Function(valueType, "STRING_AGG",
									[new SqlFunctionArgument(value, modifier : aggregateModifier), new SqlFunctionArgument(separator, suffix : suffix)],
									[true, true],
									filter: filterCondition,
									isAggregate: true,
									canBeAffectedByOrderBy: true
								);

								SetStringJoinResult(composer, fn, isNullableResult, valueType);
							});
					});

				ConfigureConcatWs(builder, nullValuesAsEmptyString, isNullableResult, withoutSeparator: withoutSeparator);

				return builder.Build(translationContext, methodCall, isExpression: translationFlags.HasFlag(TranslationFlags.Expression));
			}
		}
	}
}
