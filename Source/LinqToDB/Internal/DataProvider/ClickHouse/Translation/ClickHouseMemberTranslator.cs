using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.SqlQuery;

#pragma warning disable IDE0042

namespace LinqToDB.Internal.DataProvider.ClickHouse.Translation
{
	public class ClickHouseMemberTranslator : ProviderMemberTranslatorDefault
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

		protected override IMemberTranslator? CreateWindowFunctionsMemberTranslator()
		{
			return new ClickHouseWindowFunctionsMemberTranslator();
		}

		protected override IMemberTranslator CreateAggregateFunctionsMemberTranslator()
		{
			return new ClickHouseAggregateFunctionsMemberTranslator();
		}

		protected class ClickHouseAggregateFunctionsMemberTranslator : AggregateFunctionsMemberTranslatorBase
		{
			// ClickHouse's Bool is UInt8, so min/max apply to a comparison directly and need no 1/0 fold.
			protected override bool IsMinMaxOverBooleanSupported => true;
		}

		protected class SqlTypesTranslation : SqlTypesTranslationDefault
		{
			protected override Expression? ConvertMoney(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Decimal128).WithPrecisionScale(19, 4));

			protected override Expression? ConvertSmallMoney(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Decimal128).WithPrecisionScale(10, 4));

			protected override Expression? ConvertDateTime2(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.DateTime64));

			protected override Expression? ConvertDateTimeOffset(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.DateTime64));
		}

		protected class DateFunctionsTranslator : DateFunctionsTranslatorBase
		{
			/// <summary>
			/// A <see cref="DateTimeOffset"/> is written as its UTC instant into every one of these types - as a
			/// literal, since ClickHouse takes no query parameters - and read back at <c>+00:00</c>. <c>Date</c> and
			/// <c>Date32</c> keep the date only.
			/// </summary>
			protected override bool StoresInstant(DbDataType type)
			{
				return type.SystemType.UnwrapNullableType() == typeof(DateTimeOffset)
					&& type.DataType is DataType.DateTime or DataType.DateTime2 or DataType.DateTime64 or DataType.SmallDateTime or DataType.DateTimeOffset;
			}

			/// <summary>
			/// ClickHouse has no <c>DateTime2</c>: neither a cast, a type name nor a literal for it.
			/// </summary>
			protected override DbDataType WallClockType(ITranslationContext translationContext)
			{
				return translationContext.ExpressionFactory
					.GetDbDataType(typeof(DateTime))
					.WithDataType(DataType.DateTime64)
					.WithPrecision(7);
			}

			/// <inheritdoc />
			protected override bool RoundTripsInUtc => true;

			/// <summary>
			/// A date and an instant are both read at <c>+00:00</c>. A value sent to the server loses its offset, so a
			/// component of it would not be the one .NET reads.
			/// </summary>
			protected override bool CanReadMixedStorage(bool forShift, bool outsideValue) => !outsideValue;

			/// <summary>
			/// Re-attaches the offset the source had in the zone as an interval, computed from the instant.
			/// </summary>
			/// <remarks>
			/// An offset in the zone position keeps the next shift and a component read after it in the same wall
			/// clock, as .NET does; the visitor takes it off the wall clock, re-read as UTC.
			/// </remarks>
			protected override ISqlExpression? FromNamedZoneFrame(ITranslationContext translationContext, SqlTimeZoneConversionExpression zoned, ISqlExpression framed, DbDataType resultType)
			{
				var factory = translationContext.ExpressionFactory;

				// A ConvertZone is not lowered here; the instant it re-expresses is its operand.
				var source = zoned.Kind == SqlTimeZoneConversionKind.ConvertZone ? zoned.Value : zoned;

				var offset = factory.Expression(
					factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval),
					Precedence.Primary,
					"toIntervalSecond(timeZoneOffset(toTimeZone({0}, {1})))",
					source,
					zoned.Zone);

				return new SqlTimeZoneConversionExpression(framed, offset, SqlTimeZoneConversionKind.AttachZone, resultType);
			}

			protected override ISqlExpression? TranslateDateTimeDatePart(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, Sql.DateParts datepart)
			{
				var factory     = translationContext.ExpressionFactory;
				var intDataType = factory.GetDbDataType(typeof(int));

				return datepart switch
				{
					Sql.DateParts.Year        => factory.Function(intDataType, "toYear", dateTimeExpression),
					Sql.DateParts.Quarter     => factory.Function(intDataType, "toQuarter", dateTimeExpression),
					Sql.DateParts.Month       => factory.Function(intDataType, "toMonth", dateTimeExpression),
					Sql.DateParts.DayOfYear   => factory.Function(intDataType, "toDayOfYear", dateTimeExpression),
					Sql.DateParts.Day         => factory.Function(intDataType, "toDayOfMonth", dateTimeExpression),
					Sql.DateParts.Week        => factory.Function(intDataType, "toISOWeek", factory.AsDateTime64(dateTimeExpression)),
					Sql.DateParts.Hour        => factory.Function(intDataType, "toHour", dateTimeExpression),
					Sql.DateParts.Minute      => factory.Function(intDataType, "toMinute", dateTimeExpression),
					Sql.DateParts.Second      => factory.Function(intDataType, "toSecond", dateTimeExpression),
					Sql.DateParts.WeekDay     => factory.Function(intDataType, "toDayOfWeek", factory.Function(intDataType, "addDays", ParametersNullabilityType.SameAsFirstParameter, dateTimeExpression, factory.Value(intDataType, 1))),
					// The remainder is brought back into range because the epoch is negative before 1970 and `%`
					// truncates toward zero. `toMillisecond` answers this in one call; it needs ClickHouse 24.6.
					Sql.DateParts.Millisecond => factory.Mod(factory.Add(intDataType, factory.Mod(factory.ToUnixTimestamp64Milli(dateTimeExpression), 1000), factory.Value(intDataType, 1000)), 1000),
					_                         => null,
				};
			}

			protected override ISqlExpression? TranslateDateTimeDateAdd(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, ISqlExpression increment,
				Sql.DateParts                                                       datepart)
			{
				var factory      = translationContext.ExpressionFactory;
				var intDataType  = factory.GetDbDataType(typeof(int));
				var longDataType = factory.GetDbDataType(typeof(long));
				var dateType     = factory.GetDbDataType(dateTimeExpression);

				string? function;
				switch (datepart)
				{
					case Sql.DateParts.Year:    function = "addYears"; break;
					case Sql.DateParts.Quarter: function = "addQuarters"; break;
					case Sql.DateParts.Month:   function = "addMonths"; break;
					case Sql.DateParts.Day:     function = "addDays"; break;
					case Sql.DateParts.Week:    function = "addWeeks"; break;
					case Sql.DateParts.Hour:    function = "addHours"; break;
					case Sql.DateParts.Minute:  function = "addMinutes"; break;
					case Sql.DateParts.Second:  function = "addSeconds"; break;
					case Sql.DateParts.Millisecond:
					{
						var resultExpression = factory.Function(dateType, "fromUnixTimestamp64Nano",
							factory.Add(
								longDataType,
								factory.ToUnixTimestamp64Nano(dateTimeExpression),
								factory.Cast(factory.Multiply(factory.GetDbDataType(increment), increment, 1000000), longDataType)
							)
						);

						return resultExpression;
					}
					default:
						return null;
				}

				var result = factory.Function(dateType, function, dateTimeExpression, increment);
				return result;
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
				var factory     = translationContext.ExpressionFactory;
				var dateType    = resulType;
				var intDataType = factory.GetDbDataType(typeof(int));

				ISqlExpression resultExpression;

				if (millisecond == null)
				{
					resultExpression = factory.Function(ClickHouseExpressionExtensions.DateTimeType(dateType), "makeDateTime", year, month, day,
						hour        ?? factory.Value(intDataType, 0),
						minute      ?? factory.Value(intDataType, 0),
						second      ?? factory.Value(intDataType, 0)
					);
				}
				else
				{
					resultExpression = factory.Function(dateType, "makeDateTime64",
						year, month, day,
						hour        ?? factory.Value(intDataType, 0),
						minute      ?? factory.Value(intDataType, 0),
						second      ?? factory.Value(intDataType, 0),
						millisecond
					);

					resultExpression = factory.Cast(resultExpression, dateType.WithDataType(DataType.DateTime64));
				}

				return resultExpression;
			}

			protected override ISqlExpression? TranslateDateTimeTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				return translationContext.ExpressionFactory.AsDate32(dateExpression);
			}

			static ISqlExpression? CommonTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression)
			{
				//toInt64((toUnixTimestamp64Nano(t.DateTimeValue) - toUnixTimestamp64Nano(toDateTime64(toDate32(t.DateTimeValue), 7))) / 100)
				var factory        = translationContext.ExpressionFactory;
				var longDataType   = factory.GetDbDataType(typeof(long));
				var intDataType    = factory.GetDbDataType(typeof(int));
				var resultDataType = longDataType.WithSystemType(typeof(TimeSpan));
				var doubleDataType = factory.GetDbDataType(typeof(double));

				var resultExpression = factory.Cast(
					factory.Div(
						doubleDataType,
						factory.Sub(
							longDataType,
							factory.ToUnixTimestamp64Nano(dateExpression),
							factory.ToUnixTimestamp64Nano(factory.AsDate32(dateExpression))
						),
						factory.Value(intDataType, 100)),
					resultDataType);

				return resultExpression;
			}

			protected override ISqlExpression? TranslateDateTimeTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				return CommonTruncationToTime(translationContext, dateExpression);
			}

			protected override ISqlExpression? TranslateDateTimeOffsetTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				return CommonTruncationToTime(translationContext, dateExpression);
			}

			protected override ISqlExpression? TranslateServerNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				// CURRENT_TIMESTAMP is alias for now(), but due to CH parser bugs doesn't work sometimes
				// see CurrentTimestampUpdate test to check if it is fixed in newer versions
				return TranslateNow(translationContext, translationFlags);
			}

			protected override ISqlExpression? TranslateNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				return factory.Now(factory.GetDbDataType(typeof(DateTime)), utc: false);
			}

			protected override ISqlExpression? TranslateUtcNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				return factory.Now(factory.GetDbDataType(typeof(DateTime)), utc: true);
			}

			protected override ISqlExpression? TranslateZonedNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				return translationContext.ExpressionFactory.Now(dbDataType, utc: false);
			}

			protected override ISqlExpression? TranslateZonedUtcNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				return translationContext.ExpressionFactory.Now(dbDataType, utc: true);
			}
		}

		protected class MathMemberTranslator : MathMemberTranslatorBase
		{
			protected override ISqlExpression? TranslateRoundToEven(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
			{
				var factory = translationContext.ExpressionFactory;

				var valueType = factory.GetDbDataType(value);

				value = UncutDecimalLiteral(factory, value);

				ISqlExpression result;

				if (precision != null)
					result = factory.Function(valueType, "roundBankers", value, precision);
				else
					result = factory.Function(valueType, "roundBankers", value);
				
				return result;
			}

			// round() on a Float rounds a midpoint to even.
			protected override ISqlExpression? TranslateRoundAwayFromZero(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
			{
				var factory = translationContext.ExpressionFactory;
				var type    = factory.GetDbDataType(value);

				if (!IsFloatingPoint(type))
					return base.TranslateRoundAwayFromZero(translationContext, methodCall, value, precision);

				// the value can be a Decimal column mapped to a plain double, and CASE over a Decimal and a Float64 is a Variant
				return RoundAwayFromZeroByMagnitude(factory, value, precision, factory.Value(type, 10.0), factory.GetDbDataType(typeof(double)));
			}
		}

		protected class StringMemberTranslator : StringMemberTranslatorBase
		{
			// the '' is cast to the type of the item
			protected override bool CoalesceRefusesEmptyText(Type itemType) => itemType == typeof(decimal);

			static readonly bool[] OneArgumentNullability = new[] { true };
			static readonly bool[] TwoArgumentNullability = new[] { true, true };

			public override ISqlExpression? TranslateRight(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression length)
			{
				var factory = translationContext.ExpressionFactory;

				return factory.Function(factory.GetDbDataType(methodCall.Type), "rightUTF8", value, length);
			}

			public override ISqlExpression? TranslateTrimStart(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression? trimChars)
			{
				var factory   = translationContext.ExpressionFactory;
				var valueType = factory.GetDbDataType(value);

				if (trimChars == null)
					return factory.Function(valueType, "trimLeft", value);

				return factory.Expression(valueType, "trim(LEADING {1} FROM {0})", value, trimChars);
			}

			public override ISqlExpression? TranslateTrimEnd(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression? trimChars)
			{
				var factory   = translationContext.ExpressionFactory;
				var valueType = factory.GetDbDataType(value);

				if (trimChars == null)
					return factory.Function(valueType, "trimRight", value);

				return factory.Expression(valueType, "trim(TRAILING {1} FROM {0})", value, trimChars);
			}

			protected override Expression? TranslateStringJoin(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, bool nullValuesAsEmptyString, bool isNullableResult, bool withoutSeparator)
			{
				var builder = new AggregateFunctionBuilder();

				builder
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
							.AllowNotNullCheck(false)
							.OnBuildFunction(composer =>
							{
								var info = composer.BuildInfo;
								if (info.Value == null || (!withoutSeparator && info.Argument(0) == null))
									return;

								var f       = info.Factory;
								var valType = f.GetDbDataType(info.Value);
								var sep     = withoutSeparator
									? f.Value(f.GetDbDataType(typeof(string)), string.Empty)
									: info.Argument(0)!;                 // separator
								var strType = f.GetDbDataType(typeof(string));
								var longType= f.GetDbDataType(typeof(long));

								// 1) string.Join semantics: NULL -> '' unless IsNullFiltered
								ISqlExpression value = info.Value;
								if (!info.IsNullFiltered && nullValuesAsEmptyString)
									value = f.Coalesce(value, f.Value(valType, string.Empty));

								// Ensure String for CH
								value = f.Function(strType, "toString", value);

								// 2) FILTER
								var hasCond = info is { FilterCondition.IsTrue: false };
								var cond    = hasCond ? info.FilterCondition! : null;

								// ---------------------------
								// Helpers (typed, factory-based)
								// ---------------------------

								// groupArray / groupUniqArray (+If) with proper aggregate flags
								ISqlExpression MakeGroupArray(ISqlExpression arg)
								{
									var fn = info.IsDistinct
										? (hasCond ? "groupUniqArrayIf" : "groupUniqArray")
										: (hasCond ? "groupArrayIf" : "groupArray");

									return hasCond
										? f.Function(valType, fn,
											new[] { new SqlFunctionArgument(arg), new SqlFunctionArgument(cond!) },
											TwoArgumentNullability,
											isAggregate: true,
											canBeAffectedByOrderBy: true)
										: f.Function(valType, fn,
											new[] { new SqlFunctionArgument(arg) },
											OneArgumentNullability,
											isAggregate: true,
											canBeAffectedByOrderBy: true);
								}

								var hasOrder = info.OrderBySql.Length > 0;

								// No ORDER BY: simple path
								if (!hasOrder)
								{
									var arr    = MakeGroupArray(value);
									var joined = f.Function(strType, "arrayStringConcat", arr, sep);

									SetStringJoinResult(composer, joined, isNullableResult, strType);

									return;
								}

								// ---------------------------
								// ORDER BY (simplified rules + fallback)
								// ---------------------------

								var orderItems = info.OrderBySql; // (.expr, .desc, .nulls)

								bool IsString(int i) => f.GetDbDataType(orderItems[i].expr).SystemType == typeof(string);
								bool IsDesc(int i) => orderItems[i].desc;

								bool firstIsStringDesc       = orderItems.Length > 0 && IsString(0) && IsDesc(0);
								bool anyStringDescAfterFirst = Enumerable.Range(1, Math.Max(0, orderItems.Length - 1)).Any(i => IsString(i) && IsDesc(i));

								// Rules:
								//  - allow: numeric/date ASC/DESC anywhere (DESC via key inversion)
								//  - allow: string ASC anywhere (bytewise)
								//  - allow: string DESC only as the SINGLE ORDER key (emulated via whole-array reverse). The reverse
								//    would also flip the direction and NULLS placement of any subsequent keys, so a leading string DESC
								//    combined with any other key cannot be emulated correctly -> fallback.
								//  - otherwise => unsupported -> fallback
								bool unsupported =
									anyStringDescAfterFirst ||
									(firstIsStringDesc && orderItems.Length > 1);

								if (unsupported)
								{
									// Fallback: cannot emulate this ORDER pattern with a single arraySort key-selector.
									composer.SetFallback(fc => fc.AllowOrderBy(false));
									return;
								}

								// Build tuple (k1, k2, ..., value)
								ISqlExpression BuildTuple(IReadOnlyList<ISqlExpression> elems)
								{
									var fmt = "(" + string.Join(", ", Enumerable.Range(0, elems.Count).Select(i => "{" + i.ToString(CultureInfo.InvariantCulture) + "}")) + ")";
									return f.Fragment(fmt, elems.ToArray());
								}

								var tupleElems = new List<ISqlExpression>(orderItems.Length + 1);
								foreach (var o in orderItems)
									tupleElems.Add(o.expr);
								tupleElems.Add(value); // last is the aggregated value

								var tupleExpr = BuildTuple(tupleElems);

								// Aggregate tuples
								var tuplesArr = MakeGroupArray(tupleExpr);

								// ---- Build key selector: (t) -> (k1_nullsKey, k1_key, k2_nullsKey, k2_key, ...)
								// Nulls policy: honor an explicit Sql.NullsPosition; otherwise default ASC => NULLS FIRST, DESC => NULLS LAST.
								// When the whole array is reversed afterwards (single string DESC key), invert so the requested
								// placement survives the reverse.
								ISqlExpression MakeNullsKey(ISqlExpression t_i, bool desc, Sql.NullsPosition nulls, bool willReverse)
								{
									var nullsLast = nulls switch
									{
										Sql.NullsPosition.Last  => true,
										Sql.NullsPosition.First => false,
										_                       => desc,
									};

									if (willReverse)
										nullsLast = !nullsLast;

									return nullsLast
										? f.Fragment("if(isNull({0}), 1, 0)", t_i)  // nulls last
										: f.Fragment("if(isNull({0}), 0, 1)", t_i); // nulls first
								}

								// Numeric: DESC via Negate; ASC as-is
								ISqlExpression MakeKeyDescNumeric(ISqlExpression t_i)
								{
									var tType = f.GetDbDataType(t_i);
									return f.Negate(tType, t_i);
								}

								ISqlExpression MakeKeyAsc(ISqlExpression t_i) => t_i;

								// Date/DateTime: convert to timestamp (long) then Negate for DESC
								ISqlExpression MakeKeyDescDateTime(ISqlExpression t_i)
								{
									var ts = f.Function(longType, "toUnixTimestamp", t_i);
									return f.Negate(longType, ts);
								}

								// Strings: bytewise ASC; DESC only allowed for first key (we’ll reverse whole array later)
								ISqlExpression MakeKeyStringAsc(ISqlExpression t_i) => t_i;
								bool reverseWholeArray = false;
								ISqlExpression MakeKeyStringDescFirst(ISqlExpression t_i)
								{
									reverseWholeArray = true;   // will reverse after sorting
									return t_i;                 // sort ASC first
								}

								ISqlExpression TransformKey(ISqlExpression t_i, DbDataType srcType, bool desc, bool isFirstKey)
								{
									var st = srcType.SystemType;

									if (st == typeof(string))
									{
										if (!desc) return MakeKeyStringAsc(t_i);
										// only valid if first; detector above blocked other cases
										return MakeKeyStringDescFirst(t_i);
									}

									if (st == typeof(DateTime) || st == typeof(DateTimeOffset))
										return desc ? MakeKeyDescDateTime(t_i) : MakeKeyAsc(t_i);

									// numeric & other scalars
									return desc ? MakeKeyDescNumeric(t_i) : MakeKeyAsc(t_i);
								}

								// Collect transformed keys WITH leading nulls-key per ORDER item
								var keyElems = new List<ISqlExpression>(orderItems.Length * 2);
								for (int i = 0; i < orderItems.Length; i++)
								{
									var t_i   = f.Fragment("t.{0}", f.Value(i + 1)); // tuple key i
									var srcT  = f.GetDbDataType(orderItems[i].expr);
									var desc  = orderItems[i].desc;

									// 1) nulls policy key
									keyElems.Add(MakeNullsKey(t_i, desc, orderItems[i].nulls, willReverse: firstIsStringDesc));

									// 2) transformed key (direction encoded)
									var keyEl = TransformKey(t_i, srcT, desc, isFirstKey: i == 0);
									keyElems.Add(keyEl);
								}

								// (t) -> (k1_nullsKey, k1_key, k2_nullsKey, k2_key, ...)
								ISqlExpression BuildKeyLambda(IReadOnlyList<ISqlExpression> keys)
								{
									var keysFmt   = "(" + string.Join(", ", Enumerable.Range(0, keys.Count).Select(i => "{" + i.ToString(CultureInfo.InvariantCulture) + "}")) + ")";
									var tupleKeys = f.Fragment(keysFmt, keys.ToArray());
									return f.Fragment("(t) -> {0}", tupleKeys);
								}

								var keySelector = BuildKeyLambda(keyElems);

								// Sort: arraySort(keySelector, tuplesArr)
								ISqlExpression sortedTuples = f.Function(valType, "arraySort", keySelector, tuplesArr);

								// Reverse only if FIRST key was string DESC
								if (reverseWholeArray)
									sortedTuples = f.Function(valType, "arrayReverse", sortedTuples);

								// DISTINCT after ordering: keep first by order
								ISqlExpression valuesArr = sortedTuples;
								if (info.IsDistinct)
									valuesArr = f.Function(valType, "arrayDistinct", valuesArr);

								// Project value back: arrayMap(t -> tupleElement(t, N), valuesArr)
								var valIndex  = orderItems.Length + 1;
								var projector = f.Fragment("(t) -> tupleElement(t, {0})", f.Value(valIndex));
								var onlyVals  = f.Function(valType, "arrayMap", projector, valuesArr);

								// Join
								var finalAgg = f.Function(strType, "arrayStringConcat", onlyVals, sep);

								SetStringJoinResult(composer, finalAgg, isNullableResult, strType);
							});
					});

				//TODO: For ClickHouse we cah even add filter to ignore nulls in arrayStringConcat function

				ConfigureConcatWs(builder, nullValuesAsEmptyString, isNullableResult, withoutSeparator: withoutSeparator, functionFactory: (factory, valueType, separator, values) =>
				{
					// arrayStringConcat([t.Value3, t.Value1, t.Value2], ' -> ')

					var arrayDataType = factory.GetDbDataType(typeof(string[]));

					var argumentsArray = values.Aggregate((v1, v2) => factory.Fragment("{0}, {1}", v1, v2));

					var param = factory.Expression(arrayDataType, Precedence.Primary, "[{0}]", false, argumentsArray);

					var function = factory.Function(valueType, "arrayStringConcat", param, separator);
					return function;
				});

				return builder.Build(translationContext, methodCall, isExpression: translationFlags.HasFlag(TranslationFlags.Expression));
			}

			// empty(replaceRegexpAll(coalesce({value}, ''), '<WHITESPACES_REGEX>', ''))
			// coalesce handles null inline; no separate IS NULL OR branch needed.
			public override ISqlExpression? TranslateIsNullOrWhiteSpace(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value)
			{
				var factory     = translationContext.ExpressionFactory;
				var valueType   = factory.GetDbDataType(value);
				var literalType = factory.GetDbDataType(typeof(string));
				var boolType    = factory.GetDbDataType(typeof(bool));
				var empty       = factory.Value(literalType, string.Empty);

				var coalesced  = factory.Coalesce(value, empty);
				var replaced   = factory.Function(valueType, "replaceRegexpAll", coalesced, factory.Value(literalType, WHITESPACES_REGEX), empty);
				var emptyCheck = factory.Function(boolType, "empty", replaced);

				var predicate  = factory.ExprPredicate(emptyCheck);

				return factory.SearchCondition(isOr: false).Add(predicate);
			}
		}

		protected override ISqlExpression? TranslateNewGuidMethod(ITranslationContext translationContext, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			return factory.NonPureFunction(factory.GetDbDataType(typeof(Guid)), "generateUUIDv4");
		}

		// generateUUIDv7() requires ClickHouse 24.5+. ClickHouse has no version-dialect split in
		// linq2db, so it is emitted unconditionally (older versions predate practical support).
		protected override ISqlExpression? TranslateNewGuid7Method(ITranslationContext translationContext, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			return factory.NonPureFunction(factory.GetDbDataType(typeof(Guid)), "generateUUIDv7");
		}

		protected class GuidMemberTranslator : GuidMemberTranslatorBase
		{
			protected override ISqlExpression? TranslateGuildToString(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression guidExpr, TranslationFlags translationFlags)
			{
				// lower(toString({0}))

				var factory        = translationContext.ExpressionFactory;
				var stringDataType = factory.GetDbDataType(typeof(string));
				var toChar         = factory.Function(stringDataType, "toString", guidExpr);
				var toLower        = factory.ToLower(toChar);

				return toLower;
			}
		}

		protected class ClickHouseWindowFunctionsMemberTranslator : WindowFunctionsMemberTranslator
		{
			protected override bool IsCumeDistSupported          => false;
			protected override bool IsFrameGroupsSupported       => false;
			protected override bool IsFrameExclusionSupported    => false;
			protected override bool IsPercentileContSupported    => false;
			protected override bool IsPercentileDiscSupported    => false;
			protected override bool IsAggregateDistinctSupported => true;
			// ClickHouse supports COVAR_POP/COVAR_SAMP/CORR and the explicit STDDEV_POP/STDDEV_SAMP/VAR_POP/VAR_SAMP,
			// but not REGR_*. ClickHouse has no bare STDDEV/VARIANCE keyword; since Sql.Window.StdDev/Variance are the
			// *sample* statistics, map the bare API to the explicit sample functions (STDDEV_SAMP / VAR_SAMP) rather
			// than gating it off — same SQL ClickHouse already accepts for StdDevSamp/VarSamp.
			protected override bool   IsVarianceSupported       => true;
			protected override bool   IsVarianceBareSupported   => true;
			protected override string StdDevFunctionName        => "STDDEV_SAMP";
			protected override string VarianceFunctionName      => "VAR_SAMP";
			protected override bool   IsCorrelationSupported    => true;
			public    override bool   IsRowNumberNeedsCasting   => true;
		}
	}
}
