using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.PostgreSQL.Translation
{
	public class PostgreSQLMemberTranslator : ProviderMemberTranslatorDefault
	{
		protected override IMemberTranslator CreateSqlTypesTranslator()
		{
			return new SqlTypesTranslation();
		}

		protected override IMemberTranslator CreateDateMemberTranslator()
		{
			return new DateFunctionsTranslator();
		}

		protected override IMemberTranslator CreateMathMemberTranslator()
		{
			return new MathMemberTranslator();
		}

		protected override IMemberTranslator CreateStringMemberTranslator()
		{
			return new StringMemberTranslator();
		}

		protected override IMemberTranslator CreateGuidMemberTranslator()
		{
			return new GuidMemberTranslator();
		}

		protected override IMemberTranslator CreateAggregateFunctionsMemberTranslator()
		{
			return new PostgreSQLAggregateFunctionsMemberTranslator();
		}

		protected class SqlTypesTranslation : SqlTypesTranslationDefault
		{
			protected override Expression? ConvertTinyInt(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Int16));

			protected override Expression? ConvertMoney(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Decimal).WithPrecisionScale(19, 4));

			protected override Expression? ConvertSmallMoney(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Decimal).WithPrecisionScale(10, 4));

			protected override Expression? ConvertDateTime(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Timestamp));

			protected override Expression? ConvertDateTime2(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Timestamp));

			protected override Expression? ConvertSmallDateTime(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Timestamp));

			protected override Expression? ConvertDateTimeOffset(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Timestamp));

			protected override Expression? ConvertNVarChar(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			{
				if (!translationContext.TryEvaluate<int>(methodCall.Arguments[0], out var length))
					return null;

				return MakeSqlTypeExpression(translationContext, methodCall, typeof(string), t => t.WithLength(length).WithDataType(DataType.VarChar));
			}

			protected override Expression? ConvertDefaultNVarChar(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.VarChar));
		}

		protected class DateFunctionsTranslator : DateFunctionsTranslatorBase
		{
			protected override ISqlExpression? TranslateDateTimeDatePart(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, Sql.DateParts datepart)
			{
				var factory      = translationContext.ExpressionFactory;
				var intDbType    = factory.GetDbDataType(typeof(int));
				var doubleDbType = factory.GetDbDataType(typeof(double));

				string? partStr;

				switch (datepart)
				{
					case Sql.DateParts.Year:        partStr = "year";        break;
					case Sql.DateParts.Quarter:     partStr = "quarter";     break;
					case Sql.DateParts.Month:       partStr = "month";       break;
					case Sql.DateParts.DayOfYear:   partStr = "doy";         break;
					case Sql.DateParts.Day:         partStr = "day";         break;
					case Sql.DateParts.Week:        partStr = "week";        break;
					case Sql.DateParts.WeekDay:     partStr = "dow";         break;
					case Sql.DateParts.Hour:        partStr = "hour";        break;
					case Sql.DateParts.Minute:      partStr = "minute";      break;
					case Sql.DateParts.Second:      partStr = "second";      break;
					case Sql.DateParts.Millisecond:
					{
						// Cast(To_Char({date}, 'MS') as int

						var toCharExpression = factory.Function(factory.GetDbDataType(typeof(string)), "To_Char",ParametersNullabilityType.SameAsFirstParameter, dateTimeExpression, factory.Value("MS"));
						var castExpression   = factory.Cast(toCharExpression, intDbType);

						return castExpression;
					}
					default:
						return null;
				}

				ISqlExpression resultExpression;

				var extractDbType = doubleDbType;
				/*if (datepart == Sql.DateParts.Hour)
				{
					resultExpression = factory.Function(intDbType, "Extract", factory.Fragment(intDbType, $"{partStr} From {{0}}", dateTimeExpression));
				}
				else*/
				{
					resultExpression = factory.Cast(
						factory.Function(extractDbType, "Extract", factory.Expression(doubleDbType, $"{partStr} From {{0}}", dateTimeExpression)),
						intDbType);
				}

				if (datepart == Sql.DateParts.WeekDay)
				{
					resultExpression = factory.Increment(resultExpression);
				}

				return resultExpression;
			}

			/// <summary>
			/// PostgreSQL normalises a DateTimeOffset to UTC on write and the reader hands it back at <c>+00:00</c>,
			/// so the value a caller holds after a round-trip is a UTC one - and its components are the UTC ones.
			/// <c>EXTRACT</c> over a bare <c>timestamptz</c> renders in the session's zone instead, which is the
			/// disagreement recorded as issue #5751.
			/// </summary>
			/// <remarks>
			/// The offset the value was written with is not recoverable here and no SQL can bring it back:
			/// <c>timestamptz</c> stores the instant and discards the offset. Reading in UTC is therefore not an
			/// approximation of the original - it is exactly what the CLR answers for the value this provider returns.
			/// </remarks>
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

			/// <summary>
			/// The inverse of the UTC reading frame: a value computed as a bare <c>timestamp</c> is read back as
			/// being in UTC, giving a <c>timestamptz</c> again.
			/// </summary>
			/// <remarks>
			/// Without this an operation answering a <see cref="DateTimeOffset"/> - <c>DateAdd</c> and the
			/// <c>AddX</c> family - would leave the frame and never come back, handing the caller a zone-less value
			/// where the CLR promises an offset-carrying one.
			/// </remarks>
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
			/// <c>timestamptz</c> has no offset to carry, so the visitor lowers it into the instant.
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

			protected override ISqlExpression? TranslateDateTimeTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				// date_trunc('day', dateExpression)

				var factory = translationContext.ExpressionFactory;

				var dateTruncExpression = factory.Function(factory.GetDbDataType(dateExpression), "Date_Trunc", ParametersNullabilityType.SameAsSecondParameter, factory.Value("day"), dateExpression);

				return dateTruncExpression;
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

				ISqlExpression intervalExpr;
				switch (datepart)
				{
					case Sql.DateParts.Year:    intervalExpr = ToInterval(increment, "1 Year"); break;
					case Sql.DateParts.Quarter: intervalExpr = factory.Multiply(intervalType, ToInterval(increment, "1 Month"), 3); break;
					case Sql.DateParts.Month:   intervalExpr = ToInterval(increment, "1 Month"); break;
					case Sql.DateParts.Week:        intervalExpr = factory.Multiply(intervalType, ToInterval(increment, "1 Day"), 7); break;
					case Sql.DateParts.Hour:        intervalExpr = ToInterval(increment, "1 Hour"); break;
					case Sql.DateParts.Minute:      intervalExpr = ToInterval(increment, "1 Minute"); break;
					case Sql.DateParts.Second:      intervalExpr = ToInterval(increment, "1 Second"); break;
					case Sql.DateParts.Millisecond: intervalExpr = ToInterval(increment, "1 Millisecond"); break;
					case Sql.DateParts.Day: intervalExpr = ToInterval(increment, "1 Day"); break;
					default:
						return null;
				}

				var resultExpression = factory.Add(factory.GetDbDataType(dateTimeExpression), dateTimeExpression, intervalExpr);
				return resultExpression;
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

				ISqlExpression resultExpression;

				hour   = hour   == null ? factory.Value(intDataType, 0) : factory.Cast(hour, intDataType);
				minute = minute == null ? factory.Value(intDataType, 0) : factory.Cast(minute, intDataType);
				second = second == null ? factory.Value(doubleDataType, 0.0) : factory.Cast(second, doubleDataType);

				if (millisecond != null)
				{
					millisecond = factory.Cast(millisecond, doubleDataType);
					second      = factory.Add(doubleDataType, second, factory.Div(doubleDataType, millisecond, 1000));
				}

				resultExpression = factory.Function(dateType, "make_timestamp",
					year, month, day,
					hour,
					minute,
					second
				);

				return resultExpression;
			}

			protected override ISqlExpression? TranslateServerNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));

				return factory.NotNullExpression(dbDataType, "CURRENT_TIMESTAMP");
			}

			protected override ISqlExpression? TranslateNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				// LOCALTIMESTAMP can only used wth session timezone set, which is false for Npgsql by default
				return null;
			}

			protected override ISqlExpression? TranslateUtcNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));

				// timezone('UTC', now()) returns timestamp without tz
				// https://www.postgresql.org/docs/current/functions-datetime.html
				return factory.Function(dbDataType, "timezone", factory.Value("UTC"), factory.Function(dbDataType.WithDataType(DataType.DateTimeOffset), "now"));
			}

			protected override ISqlExpression? TranslateZonedUtcNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				// Postgres does not store original timezone, Now and UtcNow are the same instant.
				return translationContext.ExpressionFactory.Function(dbDataType, "now");
			}
		}

		protected class MathMemberTranslator : MathMemberTranslatorBase
		{
			protected override ISqlExpression? TranslateRoundToEven(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
			{
				var factory     = translationContext.ExpressionFactory;
				var decimalType = factory.GetDbDataType(typeof(decimal));

				var valueType   = factory.GetDbDataType(value);
				var shouldCast  = decimalType != valueType;

				var valueCasted = value;
				if (shouldCast)
				{
					valueCasted = factory.Cast(value, decimalType);
				}

				var result = base.TranslateRoundToEven(translationContext, methodCall, valueCasted, precision);

				if (result != null && shouldCast)
				{
					result = factory.Cast(result, valueType);
				}

				return result;
			}

			protected override ISqlExpression? TranslateRoundAwayFromZero(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
			{
				var factory   = translationContext.ExpressionFactory;
				var valueType = factory.GetDbDataType(value);

				ISqlExpression result;

				if (precision == null)
				{
					/*
					CASE
						WHEN value > 0 THEN floor(value + 0.5)
						   ELSE ceil(value - 0.5)
					   END
					 */
					result = factory.Condition(factory.Greater(value, factory.Value(valueType, 0)),
						factory.Function(valueType, "FLOOR", factory.Add(valueType, value, factory.Value(valueType, 0.5))),
						factory.Function(valueType, "CEIL",  factory.Sub(valueType, value, factory.Value(valueType, 0.5)))
					);
				}
				else
				{
					/*
					CASE
						   WHEN value >= 0 THEN floor(value * power(10, precision) + 0.5) / power(10, precision)
						   ELSE ceil(value * power(10, precision) - 0.5) / power(10, precision)
					   END
					 */
					var powerExpr = factory.Function(valueType, "POWER",
						factory.Value(valueType, 10),
						precision);

					result = factory.Condition(factory.GreaterOrEqual(value, factory.Value(valueType, 0)),
						factory.Div(
							valueType,
							factory.Function(valueType, "FLOOR",
								factory.Add(
									valueType,
									factory.Multiply(valueType, value, powerExpr),
									factory.Value(valueType, 0.5))),
							powerExpr),
						factory.Div(
							valueType,
							factory.Function(valueType, "CEIL",
								factory.Sub(
									valueType,
									factory.Multiply(valueType, value, powerExpr),
									factory.Value(valueType, 0.5))),
							powerExpr)
					);
				}

				return result;
			}

			// TranslateRoundToEven casts back to the value's own type, which for a double stored as real loses digits.
			protected override ISqlExpression? TranslateSqlRoundToEven(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
			{
				if (methodCall.Arguments[0].Type == typeof(decimal?))
					return base.TranslateSqlRoundToEven(translationContext, methodCall, value, precision);

				return RoundThroughDecimal(translationContext, value, v => TranslateRoundToEven(translationContext, methodCall, v, precision));
			}

			// Sql.Round(double, precision) rounds through numeric, as Math.Round does not.
			protected override ISqlExpression? TranslateSqlRoundAwayFromZero(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
			{
				if (methodCall.Arguments.Count < 2 || methodCall.Arguments[0].Type == typeof(decimal?))
					return base.TranslateSqlRoundAwayFromZero(translationContext, methodCall, value, precision);

				return RoundThroughDecimal(translationContext, value, v => TranslateRoundAwayFromZero(translationContext, methodCall, v, precision));
			}

			protected override ISqlExpression? TranslateTruncate(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value)
			{
				var factory    = translationContext.ExpressionFactory;
				var resultType = factory.GetDbDataType(methodCall.Type);

				// trunc(double precision, int) does not exist, and a cast to numeric keeps only 15 significant digits.
				// The cast is mandatory because trunc(NULL) is ambiguous: PostgreSQL also has trunc(macaddr).
				if (methodCall.Type != typeof(decimal?))
				{
					var doubleValue = value is SqlCastExpression cast && cast.ToType.EqualsDbOnly(resultType)
						? cast.MakeMandatory()
						: factory.Cast(value, resultType, isMandatory: true);

					return factory.Function(resultType, "Trunc", doubleValue);
				}

				return factory.Function(resultType, "Trunc", value, factory.Value(0));
			}
		}

		protected class GuidMemberTranslator : GuidMemberTranslatorBase
		{
			protected override ISqlExpression? TranslateGuildToString(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression guidExpr, TranslationFlags translationFlags)
			{
				// Cast({0} as VarChar(36))

				var factory        = translationContext.ExpressionFactory;
				var stringDataType = factory.GetDbDataType(typeof(string)).WithDataType(DataType.VarChar).WithLength(36);

				var cast  = factory.Cast(guidExpr, stringDataType);
				
				return cast;
			}
		}

		protected class PostgreSQLAggregateFunctionsMemberTranslator : AggregateFunctionsMemberTranslatorBase
		{
			protected override bool IsFilterSupported => false;
		}

		// FILTER (WHERE ...) is 9.4+, but the detector maps a 9.4 server to v93, so v95 is the lowest tier that guarantees it;
		// the same boundary PostgreSQL95WindowFunctionsMemberTranslator uses.
		protected class PostgreSQL95AggregateFunctionsMemberTranslator : PostgreSQLAggregateFunctionsMemberTranslator
		{
			protected override bool IsFilterSupported => true;
		}

		protected class StringMemberTranslator : StringMemberTranslatorBase
		{
			public override ISqlExpression? TranslateRight(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression length)
			{
				return TranslateRightAsSubstring(translationContext, methodCall);
			}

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
								{
									return;
								}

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
								{
									filterCondition = info.FilterCondition;
								}

								var aggregateModifier = info.IsDistinct ? Sql.AggregateModifier.Distinct : Sql.AggregateModifier.None;

								var fn = factory.Function(valueType, "STRING_AGG",
									[new SqlFunctionArgument(value, modifier : aggregateModifier), new SqlFunctionArgument(separator, suffix : suffix)],
									[true, true],
									filter: filterCondition,
									isAggregate : true,
									canBeAffectedByOrderBy : true
								);

								SetStringJoinResult(composer, fn, isNullableResult, valueType);
							});
					});

				ConfigureConcatWs(builder, nullValuesAsEmptyString, isNullableResult, withoutSeparator: withoutSeparator);

				return builder.Build(translationContext, methodCall, isExpression: translationFlags.HasFlag(TranslationFlags.Expression));
			}
		}

		// Window-function capability baseline for PostgreSQL 9.2/9.3. The statistical/regression window set
		// (VAR_POP/VAR_SAMP/STDDEV*/CORR/COVAR/REGR_*) has been usable as window functions since 8.4, but
		// FILTER, ordered-set / hypothetical-set WITHIN GROUP aggregates (9.4+) and the frame GROUPS mode /
		// EXCLUDE clause (11+) are enabled by the version-specific tiers below.
		protected class PostgreSQLWindowFunctionsMemberTranslator : WindowFunctionsMemberTranslator
		{
			// PostgreSQL supports the full statistical/regression window-function set with standard SQL names.
			protected override bool IsVarianceSupported         => true;
			protected override bool IsVarianceBareSupported     => true;
			protected override bool IsCorrelationSupported      => true;
			protected override bool IsLinearRegressionSupported => true;
			// Ordered-set (WITHIN GROUP) aggregates PERCENTILE_CONT/PERCENTILE_DISC were added in PostgreSQL 9.4.
			protected override bool IsPercentileContSupported   => false;
			protected override bool IsPercentileDiscSupported   => false;
			// Frame GROUPS mode and the frame EXCLUDE clause were added in PostgreSQL 11.
			protected override bool IsFrameGroupsSupported      => false;
			protected override bool IsFrameExclusionSupported   => false;
		}

		// PostgreSQL 9.5+ tier: 9.4 introduced FILTER (WHERE ...), ordered-set (WITHIN GROUP) and hypothetical-set
		// aggregates; v95 is the lowest dialect entry >= 9.4.
		protected class PostgreSQL95WindowFunctionsMemberTranslator : PostgreSQLWindowFunctionsMemberTranslator
		{
			protected override bool IsWindowFilterSupported     => true;
			protected override bool IsOrderedSetFilterSupported => true;
			protected override bool IsPercentileContSupported   => true;
			protected override bool IsPercentileDiscSupported   => true;
			// PostgreSQL supports hypothetical-set RANK/DENSE_RANK/PERCENT_RANK/CUME_DIST.
			protected override bool IsHypotheticalSetSupported  => true;
		}

		// PostgreSQL 11+ tier: adds the frame GROUPS mode and the frame EXCLUDE clause.
		protected class PostgreSQL11WindowFunctionsMemberTranslator : PostgreSQL95WindowFunctionsMemberTranslator
		{
			protected override bool IsFrameGroupsSupported    => true;
			protected override bool IsFrameExclusionSupported => true;
		}

		protected override IMemberTranslator? CreateWindowFunctionsMemberTranslator()
		{
			return new PostgreSQLWindowFunctionsMemberTranslator();
		}
	}
}
