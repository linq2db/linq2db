using System;
using System.Linq;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.SqlQuery;
using System.Globalization;

namespace LinqToDB.Internal.DataProvider.Ydb.Translation
{
	public class YdbMemberTranslator : ProviderMemberTranslatorDefault
	{
		protected override IMemberTranslator CreateStringMemberTranslator() => new StringMemberTranslator();

		protected override IMemberTranslator CreateDateMemberTranslator() => new DateFunctionsTranslator();

		protected override IMemberTranslator CreateGuidMemberTranslator() => new GuidMemberTranslator();

		protected override IMemberTranslator CreateMathMemberTranslator() => new MathMemberTranslator();

		protected class GuidMemberTranslator : GuidMemberTranslatorBase
		{
			protected override ISqlExpression? TranslateGuildToString(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression guidExpr, TranslationFlags translationFlags)
			{
				// Cast({0} as Utf8)

				var factory        = translationContext.ExpressionFactory;
				var stringDataType = factory.GetDbDataType(typeof(string)).WithDataType(DataType.NVarChar);

				var cast  = factory.Cast(guidExpr, stringDataType);

				return cast;
			}
		}

		protected class StringMemberTranslator : StringMemberTranslatorBase
		{
			protected override bool CoalesceRefusesEmptyText(Type itemType) => true;

			public override ISqlExpression? TranslateRight(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression length)
			{
				var factory    = translationContext.ExpressionFactory;
				var resultType = factory.GetDbDataType(methodCall.Type);

				var substring = new SqlExpression(
					resultType,
					"Unicode::Substring({0}, CAST(Unicode::GetLength({0}) - {1} AS UInt32), {1})",
					Precedence.Primary,
					SqlFlags.IsPure,
					ParametersNullabilityType.IfAnyParameterNullable,
					value,
					length);

				// Unicode::Substring reads a NULL count as "to the end"
				return factory.Condition(factory.IsNull(length), factory.Null(resultType), substring);
			}

			public override ISqlExpression? TranslatePadLeft(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression padding, ISqlExpression? paddingChar)
			{
				var factory = translationContext.ExpressionFactory;
				var valueTypeString = factory.GetDbDataType(value);

				return factory.Cast(
					paddingChar != null
					? factory.Function(valueTypeString, "String::LeftPad", value, padding, paddingChar)
					: factory.Function(valueTypeString, "String::LeftPad", value, padding)
					, valueTypeString, isMandatory: true);
			}

			public override ISqlExpression? TranslateLength(ITranslationContext translationContext, TranslationFlags translationFlags, ISqlExpression value)
			{
				var factory = translationContext.ExpressionFactory;
				var intType = factory.GetDbDataType(typeof(int));

				// YQL Length() returns the BYTE length of a Utf8 string; Unicode::GetLength returns the
				// character count (matching C# string.Length). It returns Uint32, so cast to Int32.
				return factory.Cast(factory.Function(intType, "Unicode::GetLength", value), intType, isMandatory: true);
			}

			public override ISqlExpression? TranslateReplace(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression oldValue, ISqlExpression newValue)
			{
				var factory = translationContext.ExpressionFactory;
				var valueTypeString = factory.GetDbDataType(value);

				newValue = factory.Coalesce(newValue, factory.Value(string.Empty));

				return factory.Function(valueTypeString, "Unicode::ReplaceAll", value, oldValue, newValue);
			}

			public override ISqlExpression? TranslateTrimStart(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression? trimChars)
			{
				return TranslateRegexTrim(translationContext, value, trimChars, atStart: true);
			}

			public override ISqlExpression? TranslateTrimEnd(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value, ISqlExpression? trimChars)
			{
				return TranslateRegexTrim(translationContext, value, trimChars, atStart: false);
			}

			// YDB/YQL has no native LTRIM/RTRIM. Emit Re2::Replace(pattern)(value, '') with an
			// anchored character-class pattern. The chars literal is constructed at translation
			// time so the pattern is a static literal — Re2 compiles it once per query plan.
			static ISqlExpression? TranslateRegexTrim(ITranslationContext translationContext, ISqlExpression value, ISqlExpression? trimChars, bool atStart)
			{
				var factory   = translationContext.ExpressionFactory;
				var valueType = factory.GetDbDataType(value);

				string pattern;
				if (trimChars == null)
				{
					pattern = atStart ? @"^\s+" : @"\s+$";
				}
				else if (trimChars is SqlValue { Value: string chars } && chars.Length > 0)
				{
					var sb = new System.Text.StringBuilder(chars.Length * 2 + 4);
					if (atStart)
						sb.Append('^');
					sb.Append('[');
					foreach (var ch in chars)
					{
						if (ch is '\\' or ']' or '^' or '-' or '[')
							sb.Append('\\');
						sb.Append(ch);
					}

					sb.Append("]+");
					if (!atStart)
						sb.Append('$');
					pattern = sb.ToString();
				}
				else
				{
					// trimChars wasn't reducible to a literal — fall back to client-side eval.
					return null;
				}

				// Re2::Replace operates on YQL String (binary bytes) and returns String?. Cast the
				// result back to Utf8? so the .NET driver materializes it as text, not base64-encoded
				// bytes. The CAST(value AS String?) on the input ensures Utf8 columns are accepted.
				return factory.Expression(valueType, "CAST(Re2::Replace({0})(CAST({1} AS String?), '') AS Utf8?)", factory.Value(valueType, pattern), value);
			}

			protected override Expression? TranslateLike(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;

				using var disposable = translationContext.UsingTypeFromExpression(methodCall.Arguments[0], methodCall.Arguments[1]);

				if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0], out var translatedField))
					return translationContext.CreateErrorExpression(methodCall.Arguments[0], type: methodCall.Type);

				if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[1], out var translatedValue))
					return translationContext.CreateErrorExpression(methodCall.Arguments[1], type: methodCall.Type);

				ISqlExpression? escape = null;

				if (methodCall.Arguments.Count == 3)
				{
					if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[2], out escape))
						return translationContext.CreateErrorExpression(methodCall.Arguments[2], type: methodCall.Type);

					if (escape is SqlValue { ValueType.DataType: not DataType.Binary } value)
						value.ValueType = value.ValueType.WithDataType(DataType.Binary);
				}

				var predicate       = factory.LikePredicate(translatedField, false, translatedValue, escape);
				var searchCondition = factory.SearchCondition().Add(predicate);

				return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, searchCondition, methodCall);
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

								if (info is { FilterCondition.IsTrue: false })
								{
									value = factory.Condition(info.FilterCondition, value, factory.Null(valueType));

									if (!info.IsGroupBy)
									{
										composer.SetFallback(f => f.AllowFilter(false));
										return;
									}
								}

								var aggregateModifier = info.IsDistinct ? Sql.AggregateModifier.Distinct : Sql.AggregateModifier.None;

								var list = info.OrderBySql.Length == 0
								? MakeList(factory, info, valueType, value)
								: WithSort(factory, info, composer, valueType, value);

								if (list != null)
								{
									var fn = factory.Function(factory.GetDbDataType(typeof(string)), "Unicode::JoinFromList", list, separator);

									SetStringJoinResult(composer, fn, isNullableResult, valueType);
								}

								static ISqlExpression MakeList(ISqlExpressionFactory factory, AggregateFunctionBuilder.AggregateBuildInfo info, DbDataType valueType, ISqlExpression value)
								{
									var aggregateModifier = info.IsDistinct ? Sql.AggregateModifier.Distinct : Sql.AggregateModifier.None;

									return factory.Function(
										valueType,
										"AGGREGATE_LIST",
										[new SqlFunctionArgument(value, modifier : aggregateModifier)],
										[true],
										isAggregate : true,
										canBeAffectedByOrderBy : false);
								}

								static ISqlExpression? WithSort(
									ISqlExpressionFactory factory,
									AggregateFunctionBuilder.AggregateBuildInfo info,
									AggregateFunctionBuilder.AggregateComposer composer,
									DbDataType valueType,
									ISqlExpression value)
								{
									var orderItems = info.OrderBySql; // (.expr, .desc, .nulls)

									bool IsString(int i) => factory.GetDbDataType(orderItems[i].expr).SystemType == typeof(string);
									bool IsDesc(int i) => orderItems[i].desc;

									bool firstIsStringDesc       = orderItems.Length > 0 && IsString(0) && IsDesc(0);
									bool anyStringAfterFirst     = Enumerable.Range(1, Math.Max(0, orderItems.Length - 1)).Any(IsString);
									bool anyStringDescAfterFirst = Enumerable.Range(1, Math.Max(0, orderItems.Length - 1)).Any(i => IsString(i) && IsDesc(i));

									// Rules:
									//  - allow: numeric/date ASC/DESC anywhere (DESC via inversion)
									//  - allow: string ASC anywhere (bytewise)
									//  - allow: string DESC only if it is the FIRST key AND there are NO other string keys after it
									//  - otherwise => unsupported -> fallback
									bool unsupported =
									anyStringDescAfterFirst ||
									(firstIsStringDesc && anyStringAfterFirst);

									if (unsupported)
									{
										// Fallback: cannot emulate this ORDER pattern with a single arraySort key-selector.
										composer.SetFallback(fc => fc.AllowOrderBy(false));
										return null;
									}

									// Build tuple (k1, k2, ..., value)
									ISqlExpression BuildTuple(IReadOnlyList<ISqlExpression> elems)
									{
										var fmt = "(" + string.Join(", ", Enumerable.Range(0, elems.Count).Select(i => "{" + i.ToString(CultureInfo.InvariantCulture) + "}")) + ")";
										return factory.Fragment(fmt, elems.ToArray());
									}

									var tupleElems = new List<ISqlExpression>(orderItems.Length + 1);
									foreach (var (expr, _, _) in orderItems)
										tupleElems.Add(expr);
									tupleElems.Add(value); // last is the aggregated value

									var tupleExpr = BuildTuple(tupleElems);

									// Aggregate tuples
									var tuplesArr = MakeList(factory, info, valueType, tupleExpr);

									// ---- Build key selector: (t) -> (k1_nullsKey, k1_key, k2_nullsKey, k2_key, ...)
									// Nulls policy: ASC => NULLS FIRST; DESC => NULLS LAST
									ISqlExpression MakeNullsKey(ISqlExpression t_i, bool desc)
									{
										return desc
										? factory.Fragment("if({0} IS NULL, 1, 0)", t_i)  // DESC: nulls last
										: factory.Fragment("if({0} IS NULL, 0, 1)", t_i); // ASC : nulls first
									}

									// Numeric: DESC via Negate; ASC as-is
									ISqlExpression MakeKeyDescNumeric(ISqlExpression t_i)
									{
										var tType = factory.GetDbDataType(t_i);
										return factory.Negate(tType, t_i);
									}

									ISqlExpression MakeKeyAsc(ISqlExpression t_i) => t_i;

									// Date/DateTime: convert to timestamp (long) then Negate for DESC
									var longType = factory.GetDbDataType(typeof(long));
									ISqlExpression MakeKeyDescDateTime(ISqlExpression t_i)
									{
										var ts = factory.Cast(t_i, longType);
										return factory.Negate(longType, ts);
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
										var t_i   = factory.Fragment("$t.{0}", factory.Value(i)); // tuple key i
										var srcT  = factory.GetDbDataType(orderItems[i].expr);
										var desc  = orderItems[i].desc;

										// 1) nulls policy key
										keyElems.Add(MakeNullsKey(t_i, desc));

										// 2) transformed key (direction encoded)
										var keyEl = TransformKey(t_i, srcT, desc, isFirstKey: i == 0);
										keyElems.Add(keyEl);
									}

									// ($t) -> { return (k1_nullsKey, k1_key, k2_nullsKey, k2_key, ...) }
									ISqlExpression BuildKeyLambda(IReadOnlyList<ISqlExpression> keys)
									{
										var keysFmt   = "(" + string.Join(", ", Enumerable.Range(0, keys.Count).Select(i => "{" + i.ToString(CultureInfo.InvariantCulture) + "}")) + ")";
										var tupleKeys = factory.Fragment(keysFmt, keys.ToArray());
										return factory.Fragment("($t) -> {{ return {0} }}", tupleKeys);
									}

									var keySelector = BuildKeyLambda(keyElems);

									// DISTINCT: apply before sort as it will destroy sort
									if (info.IsDistinct)
										tuplesArr = factory.Function(valueType, "ListUniq", tuplesArr);

									// Sort: ListSort(tuplesArr, keySelector)
									ISqlExpression sortedTuples = factory.Function(valueType, "ListSort", tuplesArr, keySelector);

									// Reverse only if FIRST key was string DESC
									if (reverseWholeArray)
										sortedTuples = factory.Function(valueType, "ListReverse", sortedTuples);

									// Project value back: ListMap(valuesArr, ($t) -> { return $t.N })
									var valIndex  = orderItems.Length;
									var projector = factory.Fragment("($t) -> {{ return $t.{0} }}", factory.Value(valIndex));
									var onlyVals  = factory.Function(valueType, "ListMap", sortedTuples, projector);

									return onlyVals;
								}
							});
					});

				ConfigureConcatWs(builder, nullValuesAsEmptyString, isNullableResult, withoutSeparator: withoutSeparator, functionFactory: (factory, valueType, separator, values) =>
				{
					// ListConcat(AsList(t.Value3, t.Value1, t.Value2), ' -> ')

					var arrayDataType = factory.GetDbDataType(typeof(string[]));
					var stringType    = factory.GetDbDataType(typeof(string));

					// AsList needs one common item type ("Cannot infer common type for Utf8 and Int32"), so a non-string
					// item of string.Join(sep, object[]) is converted to text first, inside its COALESCE(item, '')
					var items = values
						.Select(v => v switch
						{
							_ when v.SystemType?.ToUnderlying() == typeof(string)
								=> v,
							SqlCoalesceExpression { Expressions: [var item, SqlValue { Value: "" }] }
								=> factory.Coalesce(factory.Cast(item, stringType), factory.Value(stringType, string.Empty)),
							_
								=> factory.Cast(v, stringType),
						})
						.ToArray();

					var param = factory.Function(arrayDataType, "AsList", items);

					param = factory.Function(arrayDataType, "ListNotNull", param);

					var function = factory.Function(valueType, "ListConcat", param, separator);

					// ListConcat of an empty list (all values NULL) returns NULL, but ConcatStrings must yield "".
					return factory.Coalesce(function, factory.Value(string.Empty));
				});

				return builder.Build(translationContext, methodCall, isExpression: translationFlags.HasFlag(TranslationFlags.Expression));
			}

			// {value} IS NULL OR LENGTH(Unicode::Strip({value})) = 0
			public override ISqlExpression? TranslateIsNullOrWhiteSpace(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags, ISqlExpression value)
			{
				var factory    = translationContext.ExpressionFactory;
				var stringType = factory.GetDbDataType(value);
				var intType    = factory.GetDbDataType(typeof(int));

				// Unicode::Strip does not treat U+0085 (NEL) as whitespace, but .NET's char.IsWhiteSpace does,
				// so normalize it to a space before stripping.
				var normalized = factory.Function(stringType, "Unicode::ReplaceAll", ParametersNullabilityType.IfAnyParameterNullable, value, factory.Value(stringType, "\u0085"), factory.Value(stringType, " "));
				var stripped   = factory.Function(stringType, "Unicode::Strip", ParametersNullabilityType.IfAnyParameterNullable, normalized);
				var lenFn      = factory.Length(stripped);
				var predicate  = factory.Equal(lenFn, factory.Value(intType, 0));

				return WrapIsNullOrWhiteSpaceResult(translationContext, value, predicate);
			}
		}

		protected class DateFunctionsTranslator : DateFunctionsTranslatorBase
		{
			/// <summary>
			/// A <see cref="DateTimeOffset"/> is written as its UTC instant into every one of these types, by the
			/// literal writer and by a bound parameter alike, and read back at <c>+00:00</c>. <c>Date</c>, <c>Date32</c>
			/// and <c>DateTz</c> keep the date only; <c>DateTimeTz</c> and <c>DateTime2Tz</c> are zoned values, which a
			/// parameter is not converted into.
			/// </summary>
			protected override bool StoresInstant(DbDataType type)
			{
				return type.SystemType.UnwrapNullableType() == typeof(DateTimeOffset)
					&& type.DataType is DataType.DateTime or DataType.DateTime2 or DataType.DateTime64 or DataType.Timestamp64 or DataType.DateTimeOffset;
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
			/// clock, as .NET does; the visitor takes it off the wall clock.
			/// </remarks>
			protected override ISqlExpression? FromNamedZoneFrame(ITranslationContext translationContext, SqlTimeZoneConversionExpression zoned, ISqlExpression framed, DbDataType resultType)
			{
				var factory  = translationContext.ExpressionFactory;
				var wallType = WallClockType(translationContext);

				// A ConvertZone is not lowered here; the instant it re-expresses is its operand.
				var source = zoned.Kind == SqlTimeZoneConversionKind.ConvertZone ? zoned.Value : zoned;

				var offset = factory.Expression(
					factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval),
					Precedence.Primary,
					"({0} - {1})",
					new SqlTimeZoneConversionExpression(source, zoned.Zone,           SqlTimeZoneConversionKind.ToWallTime, wallType),
					new SqlTimeZoneConversionExpression(source, factory.Value("UTC"), SqlTimeZoneConversionKind.ToWallTime, wallType));

				return new SqlTimeZoneConversionExpression(framed, offset, SqlTimeZoneConversionKind.AttachZone, resultType);
			}

			protected override ISqlExpression? TranslateDateTimeTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;

				var type = factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval);
				var cast = factory.Function(type, "DateTime::TimeOfDay", dateExpression);

				return cast;
			}

			protected override ISqlExpression? TranslateServerNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));
				return factory.Function(dbDataType, "CurrentUtcTimestamp");
			}

			protected override ISqlExpression? TranslateNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				return null;
			}

			protected override ISqlExpression? TranslateUtcNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));
				return factory.Function(dbDataType, "CurrentUtcTimestamp");
			}

			protected override ISqlExpression? TranslateZonedUtcNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				return factory.Function(dbDataType, "CurrentUtcTimestamp");
			}

			protected override ISqlExpression? TranslateDateTimeDatePart(ITranslationContext translationContext, TranslationFlags translationFlag, ISqlExpression dateTimeExpression, Sql.DateParts datepart)
			{
				var f       = translationContext.ExpressionFactory;
				var intType = f.GetDbDataType(typeof(int));

				// QUARTER = (Month + 2) / 3
				if (datepart == Sql.DateParts.Quarter)
				{
					var month = f.Function(intType, "DateTime::GetMonth", dateTimeExpression);
					var two  = f.Value(intType, 2);
					var three = f.Value(intType, 3);
					return f.Div(intType, f.Add(intType, month, two), three);
				}

				string? fn = datepart switch
				{
					Sql.DateParts.Year        => "DateTime::GetYear",
					Sql.DateParts.Month       => "DateTime::GetMonth",
					Sql.DateParts.Day         => "DateTime::GetDayOfMonth",
					Sql.DateParts.DayOfYear   => "DateTime::GetDayOfYear",
					Sql.DateParts.Week        => "DateTime::GetWeekOfYearIso8601",
					Sql.DateParts.Hour        => "DateTime::GetHour",
					Sql.DateParts.Minute      => "DateTime::GetMinute",
					Sql.DateParts.Second      => "DateTime::GetSecond",
					Sql.DateParts.Millisecond => "DateTime::GetMillisecondOfSecond",
					Sql.DateParts.WeekDay     => "DateTime::GetDayOfWeek",
					_                         => null,
				};

				if (fn == null)
					return null;

				var baseExpr = f.Function(intType, fn, dateTimeExpression);

				// Adjust DayOfWeek to match T-SQL format (Sunday=1 ... Saturday=7)
				if (datepart == Sql.DateParts.WeekDay)
				{
					var seven  = f.Value(intType, 7);
					var one    = f.Value(intType, 1);
					return f.Add(intType, f.Mod(baseExpr, seven), one);
				}

				return baseExpr;
			}

			protected override ISqlExpression? TranslateDateTimeDateAdd(
					ITranslationContext translationContext, TranslationFlags translationFlag,
					ISqlExpression dateTimeExpression, ISqlExpression increment, Sql.DateParts datepart)
			{
				var f        = translationContext.ExpressionFactory;
				var dateType = f.GetDbDataType(dateTimeExpression);
				var intType  = f.GetDbDataType(typeof(int));

				if (datepart is Sql.DateParts.Year or Sql.DateParts.Month or Sql.DateParts.Quarter)
				{
					string shiftFn = datepart switch
					{
						Sql.DateParts.Year    => "DateTime::ShiftYears",
						Sql.DateParts.Month   => "DateTime::ShiftMonths",
						Sql.DateParts.Quarter => "DateTime::ShiftMonths",
						_                     => throw new InvalidOperationException(),
					};

					// ShiftYears/ShiftMonths require a non-optional Int32 second argument; the increment may be
					// a nullable / narrower integer column. CAST(x AS Int32?) widens it and Unwrap() coerces
					// the optional to Int32 (a plain factory cast is dropped for safe widenings and isn't
					// Unwrap-wrapped for a nullable source).
					var shiftArg = f.Expression(intType, "Unwrap(CAST({0} AS Int32?))", increment);

					if (datepart == Sql.DateParts.Quarter)
						shiftArg = f.Multiply(intType, shiftArg, 3);

					// DateTime::ShiftYears/ShiftMonths operate on a split datetime (Resource<TM>), not a raw
					// Timestamp — split first, shift, then re-assemble: MakeTimestamp(ShiftX(Split(x), n)).
					var split        = f.Function(dateType, "DateTime::Split", dateTimeExpression);
					var shifted      = f.Function(dateType, shiftFn, split, shiftArg);
					var makeDateTime = f.Function(dateType, "DateTime::MakeTimestamp", shifted);

					return makeDateTime;
				}

				string? intervalFn = datepart switch
				{
					Sql.DateParts.Week        => "DateTime::IntervalFromDays",
					Sql.DateParts.Day         => "DateTime::IntervalFromDays",
					Sql.DateParts.Hour        => "DateTime::IntervalFromHours",
					Sql.DateParts.Minute      => "DateTime::IntervalFromMinutes",
					Sql.DateParts.Second      => "DateTime::IntervalFromSeconds",
					Sql.DateParts.Millisecond => "DateTime::IntervalFromMilliseconds",
					_                         => null,
				};

				if (intervalFn == null)
					return null;

				// The IntervalFrom* UDFs take an integer arg (Int32 — Int64 for milliseconds). The .NET
				// Add*(double) / Sql.DateAdd signature types a *floating* increment that must be converted to
				// that width; an already-integer increment is passed through (YQL widens it to the UDF param).
				// We cast ONLY the floating case: an integer→integer cast is a no-op YQL widening already covers.
				// A floating→integer cast is a real narrowing; the YDB builder's BuildSqlCastExpression adds
				// Unwrap() for a non-null source.
				var isMs    = datepart == Sql.DateParts.Millisecond;
				var incType = f.GetDbDataType(isMs ? typeof(long) : typeof(int));
				var sysType = f.GetDbDataType(increment).SystemType.UnwrappedNullableType;

				if (sysType.IsFloatingPointType)
					increment = f.Cast(increment, incType, isMandatory: true);

				if (datepart == Sql.DateParts.Week)
					increment = f.Multiply(incType, increment, 7);

				var interval = f.Function(
						f.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval),
						intervalFn,
						increment);

				return f.Add(dateType, dateTimeExpression, interval);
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
				var f          = translationContext.ExpressionFactory;
				var stringType = f.GetDbDataType(typeof(string));
				var intType    = f.GetDbDataType(typeof(int));

				// YQL has no make-timestamp-from-parts builtin, so build the conventional
				// 'yyyy-MM-dd HH:mm:ss[.fff]' (date-only 'yyyy-MM-dd') string and CAST it; YdbSqlExpressionConvertVisitor
				// turns the string->Datetime/Timestamp cast into the ISO ParseIso8601 form (single place that
				// owns the format). Components are zero-padded via Substring(CAST(100 + x AS String), 1, 2)
				// (year is always four digits in YDB's 1970..2105 range); the Substring also keeps the
				// expression out of client-side constant folding, so an all-constant new DateTime(...) stays in
				// SQL. millisecond is supplied by the 7-arg new DateTime(...) constructor (TranslateDateTimeConstructor)
				// and emitted as the '.fff' fraction so a Timestamp result keeps sub-second precision.
				ISqlExpression Str(ISqlExpression e)  => f.Cast(e, stringType);
				ISqlExpression Pad2(ISqlExpression e) => f.Function(stringType, "Unicode::Substring", f.Cast(f.Add(intType, e, f.Value(intType, 100)),  stringType), f.Value(intType, 1), f.Value(intType, 2));
				ISqlExpression Pad3(ISqlExpression e) => f.Function(stringType, "Unicode::Substring", f.Cast(f.Add(intType, e, f.Value(intType, 1000)), stringType), f.Value(intType, 1), f.Value(intType, 3));
				ISqlExpression Sep(string v)          => f.Value(stringType, v);

				var isDateOnly = resulType.DataType == DataType.Date;
#if SUPPORTS_DATEONLY
				isDateOnly = isDateOnly || resulType.SystemType.UnwrappedNullableType == typeof(DateOnly);
#endif

				var pieces = new List<ISqlExpression>
				{
					Str(year),   Sep("-"),
					Pad2(month), Sep("-"),
					Pad2(day),
				};

				if (!isDateOnly)
				{
					pieces.Add(Sep(" "));
					pieces.Add(Pad2(hour   ?? f.Value(intType, 0))); pieces.Add(Sep(":"));
					pieces.Add(Pad2(minute ?? f.Value(intType, 0))); pieces.Add(Sep(":"));
					pieces.Add(Pad2(second ?? f.Value(intType, 0)));

					if (millisecond != null)
					{
						pieces.Add(Sep("."));
						pieces.Add(Pad3(millisecond));
					}
				}

				return f.Cast(f.Concat(pieces.ToArray()), resulType);
			}

			protected override ISqlExpression? TranslateDateTimeTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var f        = translationContext.ExpressionFactory;
				var dateType = f.GetDbDataType(dateExpression);

				// .Date drops the time-of-day, keeping a DateTime at midnight. Use the function chain
				// Split -> StartOfDay -> MakeTimestamp (as the ShiftYears path does) rather than a
				// CAST(Timestamp AS Date AS Timestamp) round-trip, whose truncation would rest on the optimizer
				// counting Timestamp -> Date as a narrowing cast pair.
				var split   = f.Function(dateType, "DateTime::Split", dateExpression);
				var startOf = f.Function(dateType, "DateTime::StartOfDay", split);

				return f.Function(dateType, "DateTime::MakeTimestamp", startOf);
			}

			/// <summary>
			/// The same chain typed as the <see cref="DateTime"/> it answers. The frame is the identity here, so the
			/// operand is still a <see cref="DateTimeOffset"/>, and a result typed that way is read back through local time.
			/// </summary>
			protected override ISqlExpression? TranslateDateTimeOffsetTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var f        = translationContext.ExpressionFactory;
				var dateType = f.GetDbDataType(dateExpression);

				var split   = f.Function(dateType, "DateTime::Split", dateExpression);
				var startOf = f.Function(dateType, "DateTime::StartOfDay", split);

				return f.Function(f.GetDbDataType(typeof(DateTime)), "DateTime::MakeTimestamp", startOf);
			}
		}

		protected class MathMemberTranslator : MathMemberTranslatorBase
		{
			protected override ISqlExpression? TranslateMaxMethod(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression xValue, ISqlExpression yValue)
				=> TranslateMinMax(translationContext, "MAX_OF", xValue, yValue);

			protected override ISqlExpression? TranslateMinMethod(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression xValue, ISqlExpression yValue)
				=> TranslateMinMax(translationContext, "MIN_OF", xValue, yValue);

			// YQL MIN_OF/MAX_OF require both arguments to have the same type — in particular two Decimals
			// must share precision/scale. Widen both to a common type that can hold either operand
			// (max integer digits, max scale) rather than forcing one onto the other's type.
			static ISqlExpression TranslateMinMax(ITranslationContext translationContext, string function, ISqlExpression xValue, ISqlExpression yValue)
			{
				var factory = translationContext.ExpressionFactory;
				var xType   = factory.GetDbDataType(xValue);
				var yType   = factory.GetDbDataType(yValue);

				if (xType.EqualsDbOnly(yType))
					return factory.Function(xType, function, xValue, yValue);

				static bool IsDecimal(DbDataType t) => t.DataType == DataType.Decimal || t.SystemType.UnwrappedNullableType == typeof(decimal);

				// Two Decimals: widen to a type holding both. Other (same-CLR) mismatch: align onto the first.
				var common = IsDecimal(xType) && IsDecimal(yType)
					? YdbMappingSchema.GetCommonDecimalType(xType, yType)
					: xType;

				if (!xType.EqualsDbOnly(common))
					xValue = factory.Cast(xValue, common);
				if (!yType.EqualsDbOnly(common))
					yValue = factory.Cast(yValue, common);

				return factory.Function(common, function, xValue, yValue);
			}

			protected override ISqlExpression? TranslatePow(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression xValue, ISqlExpression yValue)
			{
				var factory = translationContext.ExpressionFactory;

				var xType      = factory.GetDbDataType(xValue);
				var resultType = xType;

				xValue = UncutDecimalLiteral(factory, xValue);

				if (xType.DataType is not (DataType.Double or DataType.Single))
				{
					xType = factory.GetDbDataType(typeof(double));
					xValue = factory.Cast(xValue, xType);
				}

				var yType        = factory.GetDbDataType(yValue);
				var yValueResult = yValue;

				if (yType.DataType is not (DataType.Double or DataType.Single))
				{
					yValueResult = factory.Cast(yValue, xType);
				}

				var result = factory.Function(xType, "Math::Pow", xValue, yValueResult);
				if (!resultType.EqualsDbOnly(xType))
				{
					result = factory.Cast(result, resultType);
				}

				return result;
			}

			// YQL has no top-level ROUND builtin. Strategy: scale the value by 10^p, round to an integer, unscale by
			// /10^p.
			//   - Decimal: widened first to a type with room for the scaled digits and narrowed back afterwards. The
			//     value is never rounded through Double, which carries ~15-17 significant digits: a CAST that drops
			//     the scale rounds half-to-even exactly; away-from-zero corrects the ties to-even took toward zero.
			//   - Double : to-even is Math::NearbyInt(s, Math::RoundToNearest()); Math::Round rounds half toward
			//     +inf, so away-from-zero rounds the magnitude and reapplies the sign.

			protected override ISqlExpression? TranslateRoundToEven(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
				=> RoundScaled(translationContext, value, precision, false,
					(f, dt, s) => f.Function(dt, "Math::NearbyInt", s, f.Fragment("Math::RoundToNearest()")));

			protected override ISqlExpression? TranslateRoundAwayFromZero(ITranslationContext translationContext, MethodCallExpression methodCall, ISqlExpression value, ISqlExpression? precision)
				=> RoundScaled(translationContext, value, precision, true, static (f, dt, s) =>
				{
					// Math::Round rounds half toward +inf, so it equals away-from-zero only for s >= 0.
					// away(s) = (s >= 0) ? Math::Round(s) : -Math::Round(-s)
					var pos  = f.Function(dt, "Math::Round", s);
					var neg  = f.Negate(dt, f.Function(dt, "Math::Round", f.Negate(dt, s)));
					var cond = f.SearchCondition().AddGreaterOrEqual(s, f.Value(dt, 0.0), CompareNulls.LikeSql);

					return f.Condition(cond, pos, neg);
				});

			static ISqlExpression RoundScaled(
				ITranslationContext                                                         translationContext,
				ISqlExpression                                                              value,
				ISqlExpression?                                                             precision,
				bool                                                                        awayFromZero,
				Func<ISqlExpressionFactory, DbDataType, ISqlExpression, ISqlExpression>     roundToInt)
			{
				var factory = translationContext.ExpressionFactory;
				var uncut   = UncutDecimalLiteral(factory, value);

				if (ReferenceEquals(uncut, value))
					return RoundScaledValue(translationContext, value, precision, awayFromZero, roundToInt);

				// the literal is rounded at its own scale; the result keeps the type of the column it is combined with, which
				// YQL arithmetic beside that column demands
				return factory.Cast(RoundScaledValue(translationContext, uncut, precision, awayFromZero, roundToInt), factory.GetDbDataType(value));
			}

			static ISqlExpression RoundScaledValue(
				ITranslationContext                                                         translationContext,
				ISqlExpression                                                              value,
				ISqlExpression?                                                             precision,
				bool                                                                        awayFromZero,
				Func<ISqlExpressionFactory, DbDataType, ISqlExpression, ISqlExpression>     roundToInt)
			{
				var factory    = translationContext.ExpressionFactory;
				var valueType  = factory.GetDbDataType(value);
				var isDecimal  = valueType.SystemType.UnwrappedNullableType == typeof(decimal) && YdbMappingSchema.IsDecimalStorage(valueType);
				var isInferred = isDecimal && valueType.Precision == null && valueType.Scale == null;

				// rounding a Decimal to at least its scale is a no-op; with no declared scale the inferred 9 is used, so a
				// computed value carrying more scale is returned unrounded
				if (isDecimal
					&& precision is SqlValue { Value: int or long } constant
					&& Convert.ToInt64(constant.Value, CultureInfo.InvariantCulture) >= (valueType.Scale ?? YdbMappingSchema.DEFAULT_DECIMAL_SCALE))
					return value;

				var hasPrecision      = precision is not (null or SqlValue { Value: 0 } or SqlValue { Value: 0L });
				var constantPrecision = precision switch
				{
					SqlValue { Value: int pi }  => pi,
					SqlValue { Value: long pl } => (int)pl,
					_                           => (int?)null,
				};

				if (isDecimal && constantPrecision < -IntegerDigits(valueType))
					return RoundedToZero(factory, value, valueType);

				// A runtime precision gets a type per sign: once P + S + |p| exceeds 35, no type has room for both the
				// integer digits a positive precision needs and the scale a negative one needs.
				if (isDecimal && hasPrecision && constantPrecision == null)
				{
					var scale         = valueType.Scale     ?? YdbMappingSchema.DEFAULT_DECIMAL_SCALE;
					var intDigits     = (valueType.Precision ?? YdbMappingSchema.DEFAULT_DECIMAL_PRECISION) - scale;
					var precisionType = factory.GetDbDataType(precision!);
					var positiveType  = isInferred ? InferredScaledDecimalType(valueType, scale) : ScaledDecimalType(valueType, scale);
					var negativeType  = ScaledDecimalType(valueType, intDigits + scale - YdbMappingSchema.MAX_DECIMAL_PRECISION);
					var maxPrecision  = factory.Value(precisionType, scale);
					var minPrecision  = factory.Value(precisionType, scale - negativeType.Scale!.Value);
					var zeroPrecision = factory.Value(precisionType, -IntegerDigits(valueType));

					// the runtime twin of the no-op above, which bounds the integer digits positiveType reserves
					var positive = factory.Condition(
						factory.SearchCondition().AddGreater(precision!, maxPrecision, CompareNulls.LikeSql),
						maxPrecision,
						precision!);

					// a precision needing more scale than negativeType has would be rounded twice: fail instead
					var negative = factory.Function(precisionType, "Ensure",
						precision!,
						factory.SearchCondition(isOr: true).AddGreaterOrEqual(precision!, minPrecision, CompareNulls.LikeSql).AddIsNull(precision!),
						factory.Value(factory.GetDbDataType(typeof(string)), string.Create(CultureInfo.InvariantCulture, $"ROUND precision is out of range for Decimal({intDigits + scale},{scale})")));

					return factory.Condition(
						factory.SearchCondition().AddLess(precision!, zeroPrecision, CompareNulls.LikeSql),
						RoundedToZero(factory, value, valueType),
						factory.Condition(
							factory.SearchCondition().AddGreaterOrEqual(precision!, factory.Value(precisionType, 0), CompareNulls.LikeSql),
							RoundScaledAs(factory, value, valueType, positiveType, positive, awayFromZero, roundToInt),
							RoundScaledAs(factory, value, valueType, negativeType, negative, awayFromZero, roundToInt)));
				}

				// The scaled value needs p more integer digits than the source declares: Decimal(6,2) holds
				// 9999.99, so 1234.56 * 10^1 does not fit it. YDB answers an out-of-range Decimal with an empty
				// optional rather than an error, which the surrounding Unwrap then turns into a query-terminating
				// PreconditionFailed.
				var scaleType =
					isInferred                ? InferredScaledDecimalType(valueType, hasPrecision ? constantPrecision!.Value : 0) :
					isDecimal && hasPrecision ? ScaledDecimalType(valueType, constantPrecision!.Value) :
					                            valueType;

				return RoundScaledAs(factory, value, valueType, scaleType, hasPrecision ? precision : null, awayFromZero, roundToInt);
			}

			static ISqlExpression RoundScaledAs(
				ISqlExpressionFactory                                                       factory,
				ISqlExpression                                                              value,
				DbDataType                                                                  valueType,
				DbDataType                                                                  scaleType,
				ISqlExpression?                                                             precision,
				bool                                                                        awayFromZero,
				Func<ISqlExpressionFactory, DbDataType, ISqlExpression, ISqlExpression>     roundToInt)
			{
				var isDecimal  = valueType.SystemType.UnwrappedNullableType == typeof(decimal) && YdbMappingSchema.IsDecimalStorage(valueType);
				var doubleType = factory.GetDbDataType(typeof(double));

				// A double stored as Decimal rounds in Double: neither 10^p nor the scaled value need fit the column
				// (Decimal-typed, either becomes inf), and the result stays the Double it was before.
				var inDouble   = !isDecimal && precision != null && YdbMappingSchema.IsDecimalStorage(scaleType);
				var arithType  = inDouble ? doubleType : scaleType;

				// scale by 10^p in the widened type (exact for Decimal). YQL's DecimalMul demands both operands
				// carry the identical Decimal type - "Cannot calculate with different decimals: Decimal(6,2) !=
				// Decimal(7,2)" - so the value is widened first rather than multiplied by a wider literal.
				var widened = scaleType.EqualsDbOnly(valueType) ? value : factory.Cast(value, scaleType);
				var scaled  = precision != null ? factory.Multiply(arithType, widened, Pow10(factory, arithType, precision)) : value;

				ISqlExpression back;

				if (isDecimal)
				{
					// a computed value (SUM, a product) need not have the type inferred for it, and the tie
					// arithmetic in RoundDecimal demands identical Decimal types
					if (precision == null)
						scaled = factory.Cast(value, scaleType, isMandatory: true);

					back = RoundDecimal(factory, scaled, scaleType, awayFromZero);
				}
				else
				{
					var rounded = roundToInt(factory, doubleType, factory.Cast(scaled, doubleType));

					back = inDouble || scaleType.EqualsDbOnly(doubleType) ? rounded : factory.Cast(rounded, scaleType);
				}

				var result = precision != null ? factory.Div(arithType, back, Pow10(factory, arithType, precision)) : back;

				// narrow back to the value's type: YQL arithmetic and IF demand identical Decimal types
				return scaleType.EqualsDbOnly(valueType) ? result : factory.Cast(result, valueType);
			}

			// The casts are the rounding itself, so they are mandatory: no cast-pair fold may reduce
			// CAST(CAST(s AS Decimal(P,0)) AS Decimal(P,S)) to s. Decimal(P,0) keeps S spare integer digits, so the carry
			// and the +-1 below cannot overflow it.
			static ISqlExpression RoundDecimal(ISqlExpressionFactory factory, ISqlExpression scaled, DbDataType scaleType, bool awayFromZero)
			{
				var scale     = scaleType.Scale     ?? YdbMappingSchema.DEFAULT_DECIMAL_SCALE;
				var precision = scaleType.Precision ?? YdbMappingSchema.DEFAULT_DECIMAL_PRECISION;

				if (scale == 0)
					return scaled;

				var intType = new DbDataType(scaleType.SystemType, scaleType.DataType, null, scaleType.Length, precision, 0);

				// YQL refuses a CAST between Decimal(P,P) and Decimal(P,0) either way. With no integer digits
				// |scaled| < 1, so the result is 0, or +-1, which Decimal(P,P) cannot hold: fail the query.
				if (precision == scale)
				{
					var half     = factory.Value(scaleType,  0.5m);
					var negHalf  = factory.Value(scaleType, -0.5m);
					var fitsZero = awayFromZero
						? factory.SearchCondition().AddLess       (scaled, half, CompareNulls.LikeSql).AddGreater       (scaled, negHalf, CompareNulls.LikeSql)
						: factory.SearchCondition().AddLessOrEqual(scaled, half, CompareNulls.LikeSql).AddGreaterOrEqual(scaled, negHalf, CompareNulls.LikeSql);

					return factory.Function(scaleType, "Ensure",
						factory.Sub(scaleType, scaled, scaled),
						factory.SearchCondition(isOr: true).Add(fitsZero).AddIsNull(scaled),
						factory.Value(factory.GetDbDataType(typeof(string)), string.Create(CultureInfo.InvariantCulture, $"ROUND result is out of range for Decimal({precision},{scale})")));
				}

				var evenInt = factory.Cast(scaled, intType, isMandatory: true);
				var even    = factory.Cast(evenInt, scaleType, isMandatory: true);

				if (!awayFromZero)
					return even;

				// to-even differs from away-from-zero only on a tie it resolved toward zero
				var diff = factory.Sub(scaleType, even, scaled);
				var zero = factory.Value(scaleType, 0m);
				var one  = factory.Value(intType, 1m);

				return factory.Condition(
					factory.SearchCondition()
						.AddEqual(diff, factory.Value(scaleType, -0.5m), CompareNulls.LikeSql)
						.AddGreater(scaled, zero, CompareNulls.LikeSql),
					factory.Cast(factory.Add(intType, evenInt, one), scaleType, isMandatory: true),
					factory.Condition(
						factory.SearchCondition()
							.AddEqual(diff, factory.Value(scaleType, 0.5m), CompareNulls.LikeSql)
							.AddLess(scaled, zero, CompareNulls.LikeSql),
						factory.Cast(factory.Sub(intType, evenInt, one), scaleType, isMandatory: true),
						even));
			}

			// a Precision-only mapping (Decimal(5) with the default scale 9) has none, not a negative count
			static int IntegerDigits(DbDataType valueType)
				=> Math.Max((valueType.Precision ?? YdbMappingSchema.DEFAULT_DECIMAL_PRECISION) - (valueType.Scale ?? YdbMappingSchema.DEFAULT_DECIMAL_SCALE), 0);

			// Every value of the type is below 10^intDigits, so a precision past its integer digits rounds it to 0. A
			// computed value can exceed the type inferred for it: one reaching the bound (at most 10^28, the largest
			// decimal literal) fails rather than becoming 0, and the 0 is cast to the inferred type, as every other
			// result is, since YQL arithmetic and IF reject Decimals of different types.
			static ISqlExpression RoundedToZero(ISqlExpressionFactory factory, ISqlExpression value, DbDataType valueType)
			{
				var precision = valueType.Precision ?? YdbMappingSchema.DEFAULT_DECIMAL_PRECISION;
				var scale     = valueType.Scale     ?? YdbMappingSchema.DEFAULT_DECIMAL_SCALE;
				var boundType = new DbDataType(valueType.SystemType, valueType.DataType, null, valueType.Length, YdbMappingSchema.MAX_DECIMAL_PRECISION, 0);
				var bound     = (decimal)Math.Pow(10, Math.Min(IntegerDigits(valueType), 28));

				var zero = factory.Function(valueType, "Ensure",
					factory.Sub(valueType, value, value),
					factory.SearchCondition(isOr: true)
						.Add(factory.SearchCondition()
							.AddLess   (value, factory.Value(boundType,  bound), CompareNulls.LikeSql)
							.AddGreater(value, factory.Value(boundType, -bound), CompareNulls.LikeSql))
						.AddIsNull(value),
					factory.Value(factory.GetDbDataType(typeof(string)), string.Create(CultureInfo.InvariantCulture, $"ROUND value is out of range for Decimal({precision},{scale})")));

				return factory.Cast(zero, valueType, isMandatory: true);
			}

			// valueType widened by the rounding digits, clamped to what YQL accepts. The source scale is never
			// cut: dropping fractional digits corrupts every row, while running out of integer digits fails the
			// values that no longer fit rather than misrounding them. 10^p needs an integer digit even when the type
			// has none. A negative precision shifts digits the other way, so it widens the scale instead.
			static DbDataType ScaledDecimalType(DbDataType valueType, int p)
			{
				var scale     = valueType.Scale ?? YdbMappingSchema.DEFAULT_DECIMAL_SCALE;
				var intDigits = (valueType.Precision ?? YdbMappingSchema.DEFAULT_DECIMAL_PRECISION) - scale;

				if (p > 0)
					intDigits = Math.Max(intDigits, 1) + p;
				else
					scale = Math.Min(scale - p, YdbMappingSchema.MAX_DECIMAL_PRECISION);

				intDigits     = Math.Min(intDigits, YdbMappingSchema.MAX_DECIMAL_PRECISION - scale);

				// without the DbType, which would otherwise be rendered in place of the computed type
				return new DbDataType(valueType.SystemType, valueType.DataType, null, valueType.Length, intDigits + scale, scale);
			}

			// A Decimal with neither precision nor scale (a computed value, or a column mapped with neither): linq2db infers
			// Decimal(22,9), while YQL computes a value in its operands' type, which can carry more scale (H + H over
			// Decimal(20,12) is Decimal(20,12)). Keep the inferred integer digits, plus a positive p, and give every remaining
			// digit to scale, so the work type does not round it first.
			static DbDataType InferredScaledDecimalType(DbDataType valueType, int p)
			{
				var intDigits = YdbMappingSchema.DEFAULT_DECIMAL_PRECISION - YdbMappingSchema.DEFAULT_DECIMAL_SCALE + Math.Max(p, 0);

				return new DbDataType(valueType.SystemType, valueType.DataType, null, valueType.Length, YdbMappingSchema.MAX_DECIMAL_PRECISION, YdbMappingSchema.MAX_DECIMAL_PRECISION - intDigits);
			}

			// 10^precision rendered in the requested type (decimal or double).
			static ISqlExpression Pow10(ISqlExpressionFactory factory, DbDataType type, ISqlExpression precision)
			{
				var isDecimal = type.SystemType.UnwrappedNullableType == typeof(decimal);

				return precision switch
				{
					SqlValue { Value: int p }   => factory.Value(type, isDecimal ? (object)(decimal)Math.Pow(10, p)  : Math.Pow(10, p)),
					SqlValue { Value: long pl }  => factory.Value(type, isDecimal ? (object)(decimal)Math.Pow(10, pl) : Math.Pow(10, pl)),
					_                           => factory.Cast(
						factory.Function(factory.GetDbDataType(typeof(double)), "Math::Pow",
							factory.Value(factory.GetDbDataType(typeof(double)), 10.0),
							factory.Cast(precision, factory.GetDbDataType(typeof(double)))),
						type),
				};
			}
		}

		protected class YdbWindowFunctionsMemberTranslator : WindowFunctionsMemberTranslator
		{
			// YDB window-function support, validated against ydbplatform/local-ydb:
			// only ROWS frames are accepted — RANGE, GROUPS and frame EXCLUDE are rejected by the engine;
			// PERCENTILE_CONT / PERCENTILE_DISC are unsupported. IGNORE/RESPECT NULLS works for
			// FIRST_VALUE/LAST_VALUE/NTH_VALUE but not LEAD/LAG, and there is no NTH_VALUE FROM LAST.
			// FILTER, KEEP, DISTINCT-in-window and ordered-set FILTER inherit the base 'unsupported' defaults.
			protected override bool IsFrameRangeSupported         => false;
			protected override bool IsFrameGroupsSupported        => false;
			protected override bool IsFrameExclusionSupported     => false;
			protected override bool IsPercentileContSupported     => false;
			protected override bool IsPercentileDiscSupported     => false;
			protected override bool IsValueNullTreatmentSupported => true;
			// LEAD/LAG accept value + offset only — the default-value argument is rejected.
			protected override bool IsLeadLagDefaultSupported     => false;
		}

		protected override IMemberTranslator? CreateWindowFunctionsMemberTranslator()
		{
			return new YdbWindowFunctionsMemberTranslator();
		}
	}
}
