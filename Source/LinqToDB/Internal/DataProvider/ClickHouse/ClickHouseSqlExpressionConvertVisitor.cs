using System;
using System.Collections.Generic;
using System.Numerics;

using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.ClickHouse
{
	public class ClickHouseSqlExpressionConvertVisitor : SqlExpressionConvertVisitor
	{
		readonly ClickHouseOptions _providerOptions;

		public ClickHouseSqlExpressionConvertVisitor(bool allowModify, ClickHouseOptions providerOptions) : base(allowModify)
		{
			_providerOptions = providerOptions;
		}

		protected override bool SupportsNullInColumn             => false;
		protected override bool ConcatRequiresExplicitStringCast => false;

		/// <summary>
		/// <c>intDiv</c>, because ClickHouse's <c>/</c> produces a float even between two integers.
		/// </summary>
		protected override ISqlExpression TruncateDivide(ISqlExpression value, long divisor)
		{
			var longType = Factory.GetDbDataType(typeof(long));

			return Factory.Function(longType, "intDiv", value, Factory.Value(longType, divisor));
		}

		/// <summary>
		/// A decimal quotient has the scale of its dividend here, so the remainder keeps the scale a decimal literal is
		/// written with: with scale 0, a further division of it would lose its fraction.
		/// </summary>
		internal override int? GetDecimalRemainderScale(DbDataType decimalType)
		{
			return decimalType.Scale ?? ClickHouseMappingSchema.DEFAULT_DECIMAL_SCALE;
		}

		/// <inheritdoc />
		public override bool CanLowerIntervalDifference => true;

		/// <summary>
		/// Elapsed ticks from the nanosecond timestamps, divided by a hundred.
		/// </summary>
		/// <remarks>
		/// An operand is coerced to <c>DateTime64(7)</c>, which is a tick exactly, so its nanosecond value is a whole
		/// multiple of a hundred and the division is exact. A <c>DateTime64</c> finer than a tick keeps its own
		/// precision, so it is truncated to whole ticks.
		/// <c>date_diff</c> is not used because its finest unit is the second.
		/// <para>
		/// Nanoseconds in an <see cref="long"/> reach from 1678 to 2262, narrower than what a
		/// <c>DateTime64(7)</c> column itself holds. That is the same boundary the millisecond form of
		/// <c>DateAdd</c> already works within on this provider.
		/// </para>
		/// <para>
		/// The span between two of them is narrower still, because the subtraction is taken in nanoseconds as well:
		/// two endpoints inside that window can differ by more than an <see cref="long"/> holds, so the usable span
		/// is about 292 years rather than the 584 the endpoints cover. ClickHouse wraps instead of raising, so a
		/// wider difference comes back as a plausible-looking wrong number.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			var longType = Factory.GetDbDataType(typeof(long));

			var nanoseconds = Factory.Sub(longType,
				Factory.ToUnixTimestamp64Nano(element.End),
				Factory.ToUnixTimestamp64Nano(element.Start));

			return TruncateDivide(nanoseconds, 100L);
		}

		/// <inheritdoc />
		/// <remarks>Lowered below without going through <c>FinestDateUnit</c>, which the default reads.</remarks>
		public override bool CanLowerIntervalShift => true;

		/// <summary>
		/// Shifts by the interval expressed in nanoseconds, the unit that matches what a tick is.
		/// </summary>
		/// <remarks>
		/// <c>toIntervalNanosecond</c> takes an expression, so the count needs no decomposition. Scaling ticks up
		/// by a hundred caps the amount at <c>long.MaxValue / 100</c> - about 292 years, far short of what a
		/// <c>TimeSpan</c> holds, but past any span these timestamps measure exactly: <see cref="ElapsedTicks"/>
		/// above carries the same ceiling, and for the same reason.
		/// <para>
		/// The date being shifted is coerced as well: a sub-second interval cannot be added to a <c>Date</c> or a
		/// <c>Date32</c>, which ClickHouse refuses with <c>addNanoseconds cannot be used with Date32</c>.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			var longType = Factory.GetDbDataType(typeof(long));
			var interval = Factory.Function(longType, "toIntervalNanosecond", Factory.Multiply(longType, element.Interval, 100L));
			var temporal = Factory.AsDateTime64(element.Temporal);
			var type     = Factory.GetDbDataType(temporal);

			return element.IsSubtract
				? Factory.Sub(type, temporal, interval)
				: Factory.Add(type, temporal, interval);
		}

		/// <summary>
		/// A <c>DateTime64</c> holds the instant and labels it with a zone, which no reader hands back as an offset, so
		/// a value converted to a zone cannot be produced. Reading the wall clock in a zone and attaching a zone to a
		/// wall clock can.
		/// </summary>
		public override bool CanLowerTimeZoneConversion(SqlTimeZoneConversionKind kind)
			=> kind != SqlTimeZoneConversionKind.ConvertZone;

		/// <summary>
		/// <c>toTimeZone</c> takes its zone as a constant: a column fails with <c>Code 44</c>.
		/// </summary>
		public override bool RequiresConstantTimeZone => true;

		/// <remarks>
		/// Both directions go through the wall clock's text. Re-read without a zone it would follow the session's, so
		/// a wall clock is re-read as UTC, which keeps it what it says; an attached value is taken back to UTC, the
		/// zone a <see cref="DateTimeOffset"/> is written in.
		/// </remarks>
		protected override ISqlExpression? LowerTimeZoneConversion(SqlTimeZoneConversionExpression element)
		{
			return element.Kind switch
			{
				SqlTimeZoneConversionKind.ToWallTime => ZoneConversion(element.Type, Precedence.Primary, "toDateTime64(toString(toTimeZone({0}, {1})), 7, 'UTC')", element.Value, element.Zone),

				// An offset computed as an interval is taken off the wall clock, re-read as UTC.
				SqlTimeZoneConversionKind.AttachZone when element.Zone.SystemType == typeof(TimeSpan) || element.Zone.SystemType == typeof(TimeSpan?)
					=> ZoneConversion(element.Type, Precedence.Primary, "toTimeZone(toDateTime64(toString({0}), 7, 'UTC') - {1}, 'UTC')", element.Value, element.Zone),

				SqlTimeZoneConversionKind.AttachZone => ZoneConversion(element.Type, Precedence.Primary, "toTimeZone(toDateTime64(toString({0}), 7, {1}), 'UTC')", element.Value, element.Zone),
				_                                    => null,
			};
		}

		/// <summary>
		/// Coerces a date/time operand of <c>IN</c> to <c>DateTime64</c> when a value in the list is one, or may
		/// be one: the values of a captured collection beside a computed operand keep their own type when written. A
		/// <c>DateOnly</c> operand is left as is: its values have no time part and are written as dates.
		/// </summary>
		/// <remarks>
		/// ClickHouse converts the list to the operand's type and refuses a lossy conversion with <c>Type mismatch in
		/// IN or VALUES section</c>, where a comparison would promote both sides.
		/// </remarks>
		protected internal override IQueryElement VisitInListPredicate(SqlPredicate.InList predicate)
		{
			var newElement = base.VisitInListPredicate(predicate);

			if (newElement is SqlPredicate.InList inList
				&& Factory.GetDbDataType(inList.Expr1) is { DataType: DataType.DateTime or DataType.Date or DataType.Date32 or DataType.DateTime64 }
				&& (inList.Values.Exists(v => Factory.GetDbDataType(v).DataType == DataType.DateTime64)
					|| (inList.Values is [SqlParameter] && CanCarryTime(inList.Expr1) && !QueryHelper.IsStoredColumn(inList.Expr1))))
			{
				return new SqlPredicate.InList(Factory.AsDateTime64(inList.Expr1, keepPrecision: QueryHelper.IsStoredColumn(inList.Expr1)), inList.WithNull, inList.IsNot, inList.Values);
			}

			return newElement;

			static bool CanCarryTime(ISqlExpression expr) => expr.SystemType?.ToUnderlying() is var type && (type == typeof(DateTime) || type == typeof(DateTimeOffset));
		}

		#region LIKE

		// https://clickhouse.com/docs/en/sql-reference/ansi/#feature-status E061-05
		// https://clickhouse.com/docs/en/sql-reference/operators/#like-function

		public override bool     LikeIsEscapeSupported  => false;
		public override string   LikeEscapeCharacter    => "\\";
		public override string[] LikeCharactersToEscape => ClickHouseLikeCharactersToEscape;

		private static readonly string[] ClickHouseLikeCharactersToEscape = { "%", "_" };

		public override ISqlPredicate ConvertLikePredicate(SqlPredicate.Like predicate)
		{
			// remove ESCAPE clause
			if (predicate.Escape != null)
				return new SqlPredicate.Like(predicate.Expr1, predicate.IsNot, predicate.Expr2, null);

			return base.ConvertLikePredicate(predicate);
		}

		#endregion

		public override ISqlPredicate ConvertSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			var caseSensitive = predicate.CaseSensitive.EvaluateBoolExpression(EvaluationContext)
				?? true;

			var searchExpr = predicate.Expr2;
			var dataExpr   = predicate.Expr1;

			var subStrPredicate = predicate.Kind switch
			{
				SqlPredicate.SearchString.SearchKind.StartsWith when caseSensitive =>
					new SqlPredicate.Expr(
						new SqlFunction(MappingSchema.GetDbDataType(typeof(bool)), "startsWith", dataExpr, searchExpr)
					),

				SqlPredicate.SearchString.SearchKind.StartsWith when !caseSensitive =>
					new SqlPredicate.Expr(
						new SqlFunction(
							MappingSchema.GetDbDataType(typeof(bool)),
							"startsWith",
							PseudoFunctions.MakeToLower(dataExpr, MappingSchema),
							PseudoFunctions.MakeToLower(searchExpr, MappingSchema)
						)
					),

				SqlPredicate.SearchString.SearchKind.EndsWith when caseSensitive =>
					new SqlPredicate.Expr(
						new SqlFunction(MappingSchema.GetDbDataType(typeof(bool)), "endsWith", dataExpr, searchExpr)
					),

				SqlPredicate.SearchString.SearchKind.EndsWith when !caseSensitive =>
					new SqlPredicate.Expr(
						new SqlFunction(
							MappingSchema.GetDbDataType(typeof(bool)),
							"endsWith",
							PseudoFunctions.MakeToLower(dataExpr, MappingSchema),
							PseudoFunctions.MakeToLower(searchExpr, MappingSchema)
						)
					),

				SqlPredicate.SearchString.SearchKind.Contains =>
					new SqlPredicate.ExprExpr(
						new SqlFunction(MappingSchema.GetDbDataType(typeof(bool)), caseSensitive ? "position" : "positionCaseInsensitive", dataExpr, searchExpr),
						SqlPredicate.Operator.Greater,
						new SqlValue(0),
						unknownAsValue: null
					),

				_ => null,
			};

			return subStrPredicate switch
			{
				{ } => subStrPredicate.MakeNot(predicate.IsNot),
				_   => base.ConvertSearchStringPredicate(predicate),
			};
		}

		public override ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			return element.Operation switch
			{
				SqlUnaryOperation.BitwiseNegation => new SqlFunction(element.Type, "bitNot", element.Expr),
				SqlUnaryOperation.Negation        => new SqlFunction(element.Type, "negate", element.Expr),
				_                                 => base.ConvertSqlUnaryExpression(element),
			};
		}

		// A coalesce or a condition is typed by its first operand, while its value can come from a decimal one, and so is a
		// subquery column over one. By the time a remainder is converted here, a coalesce is a Coalesce function. A decimal
		// literal is written as a Decimal whatever type it takes from an integer beside it.
		bool IsDecimalOperand(ISqlExpression expression)
		{
			return expression switch
			{
				SqlValue { Value: decimal }               => true,
				SqlColumn column                          => IsDecimalOperand(column.Expression),
				SqlCoalesceExpression coalesce            => IsAnyDecimalOperand(coalesce.Expressions),
				SqlFunction { Name: "Coalesce" } function => IsAnyDecimalOperand(function.Parameters),
				SqlConditionExpression condition          => IsDecimalOperand(condition.TrueValue) || IsDecimalOperand(condition.FalseValue),
				_                                         => QueryHelper.GetDbDataType(expression, MappingSchema).DataType
					is DataType.Decimal32
					or DataType.Decimal64
					or DataType.Decimal128
					or DataType.Decimal256,
			};

			bool IsAnyDecimalOperand(ISqlExpression[] operands)
			{
				foreach (var operand in operands)
				{
					if (IsDecimalOperand(operand))
						return true;
				}

				return false;
			}
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			switch (element)
			{
				case SqlBinaryExpression(var type, var left, "%", var right):
				{
					// % operation not implemented for decimal arguments and we need to cast them to supported type
					// also see https://github.com/ClickHouse/ClickHouse/issues/39287

					var leftType  = QueryHelper.GetDbDataType(left, MappingSchema);
					var rightType = QueryHelper.GetDbDataType(right, MappingSchema);

					var leftIsDecimal  = IsDecimalOperand(left);
					var rightIsDecimal = IsDecimalOperand(right);

					if (!leftIsDecimal && !rightIsDecimal)
						break;

					// A remainder the query builder typed as an integer has whole operands: Int128 holds every whole
					// value of a Decimal128 and keeps it exact, where Float64 loses the last digits of a value with scale
					// 10 from about 9.2e8 up. Otherwise the decimal operands are computed in Float64. Either way every
					// decimal operand is cast, as an Int128 beside a Decimal is wrong or overflows; an integer operand
					// is taken as it is.
					var computeType = type.SystemType.UnwrapNullableType().IsIntegerType
						? new DbDataType(typeof(BigInteger), DataType.Int128)
						: new DbDataType(typeof(double),     DataType.Double);

					if (leftIsDecimal)
						left  = PseudoFunctions.MakeCast(left,  computeType, new SqlDataType(leftType));

					if (rightIsDecimal)
						right = PseudoFunctions.MakeCast(right, computeType, new SqlDataType(rightType));

					// Precedence carried over from the operand being rebuilt. Left unstated it defaults to Unknown,
					// which the renderer reads as binding loosest - bracketing this node wherever it sits, while
					// wrapping nothing beneath it.
					return PseudoFunctions.MakeCast(new SqlBinaryExpression(computeType.SystemType, left, "%", right, element.Precedence), QueryHelper.GetDbDataType(element, MappingSchema), new SqlDataType(computeType));
				}
				case SqlBinaryExpression(var type, var left, "/", var right):
				{
					// "/" operation needs appropriate casting

					var leftType  = QueryHelper.GetDbDataType(left, MappingSchema);
					var rightType = QueryHelper.GetDbDataType(right, MappingSchema);
					var rewrite   = false;

					if (leftType.DataType is DataType.Decimal32 or DataType.Decimal64 or DataType.Decimal128 or DataType.Decimal256)
					{
						left    = PseudoFunctions.MakeCast(left, new DbDataType(typeof(double), DataType.Double), new SqlDataType(leftType));
						rewrite = true;
					}

					if (rightType.DataType is DataType.Decimal32 or DataType.Decimal64 or DataType.Decimal128 or DataType.Decimal256)
					{
						right   = PseudoFunctions.MakeCast(right, new DbDataType(typeof(double), DataType.Double), new SqlDataType(rightType));
						rewrite = true;
					}

					if (rewrite)
					{
						var newBinary = new SqlBinaryExpression(left.SystemType!, left, "/", right);
						return new SqlCastExpression(newBinary, leftType, null, false);
					}

					break;
				}

				case SqlBinaryExpression(var type, var left, "|", var right)    :
					return new SqlFunction(type, "bitOr", left, right);
				case SqlBinaryExpression(var type, var left, "&", var right)    :
					return new SqlFunction(type, "bitAnd", left, right);
				case SqlBinaryExpression(var type, var left, "^", var right)    :
					return new SqlFunction(type, "bitXor", left, right);
			}

			return base.ConvertSqlBinaryExpression(element);
		}

		// ClickHouse provides several ways to specify type:
		// - to<TYPE_NAME> functions
		// - ::TYPE pgsql-like type hint
		// - CAST function
		//
		// we use functions in most of places
		// [target type, type conversion function name]
		internal static readonly IReadOnlyDictionary<DataType, string> ClickHouseConvertFunctions = new Dictionary<DataType, string>()
		{
			{ DataType.Byte      , "toUInt8"      },
			{ DataType.SByte     , "toInt8"       },
			{ DataType.UInt16    , "toUInt16"     },
			{ DataType.Int16     , "toInt16"      },
			{ DataType.UInt32    , "toUInt32"     },
			{ DataType.Int32     , "toInt32"      },
			{ DataType.UInt64    , "toUInt64"     },
			{ DataType.Int64     , "toInt64"      },
			{ DataType.UInt128   , "toUInt128"    },
			{ DataType.Int128    , "toInt128"     },
			{ DataType.UInt256   , "toUInt256"    },
			{ DataType.Int256    , "toInt256"     },

			{ DataType.Single    , "toFloat32"    },
			{ DataType.Double    , "toFloat64"    },

			{ DataType.Boolean   , "toBool"       },

			{ DataType.Guid      , "toUUID"       },

			{ DataType.Date      , "toDate"       },
			{ DataType.Date32    , "toDate32"     },

			{ DataType.DateTime  , "toDateTime"   },
			{ DataType.DateTime64, "toDateTime64" },

			{ DataType.Decimal32 , "toDecimal32"  },
			{ DataType.Decimal64 , "toDecimal64"  },
			{ DataType.Decimal128, "toDecimal128" },
			{ DataType.Decimal256, "toDecimal256" },

			{ DataType.Char ,      "toString"     },
			{ DataType.NChar ,     "toString"     },
			{ DataType.VarChar   , "toString"     },
			{ DataType.NVarChar  , "toString"     },
			{ DataType.VarBinary , "toString"     },

			{ DataType.Json      , "toJSONString" },

			{ DataType.IPv4      , "toIPv4"       },
			{ DataType.IPv6      , "toIPv6"       },
		};

		public override ISqlExpression ConvertSqlExtendedFunction(SqlExtendedFunction func)
		{
			switch (func.FunctionName)
			{
				case "MAX":
				case "MIN":
				case "AVG":
				case "SUM":
				{
					var canBeNullable = func.CanBeNullable(NullabilityContext);
					var suffix        = canBeNullable ? "OrNull" : null;

					// use standard-compatible aggregates
					// https://github.com/ClickHouse/ClickHouse/pull/16123
					if (suffix != null && func.IsAggregate && _providerOptions.UseStandardCompatibleAggregates)
					{
						return func.WithFunctionName(func.FunctionName.ToLowerInvariant() + suffix);
					}

					break;
				}
			}

			return base.ConvertSqlExtendedFunction(func);
		}

		// Date and DateTime start at 1970-01-01; the mapping schema writes a date mapped to any other type as Date32 or DateTime64,
		// from 1900-01-01, or refuses it.
		static DateTime LeastDate(DataType dataType)
		{
			return dataType is DataType.Date or DataType.DateTime ? new DateTime(1970, 1, 1) : new DateTime(1900, 1, 1);
		}

		public override ISqlExpression ConvertDefaultValue(SqlDefaultValueExpression expression)
		{
			return RaiseDefaultDate(expression, LeastDate(expression.Type.DataType)) ?? base.ConvertDefaultValue(expression);
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			switch (func.Name)
			{
				case "MAX":
				case "MIN":
				case "AVG":
				case "SUM":
				{
					var canBeNullable = func.CanBeNullable(NullabilityContext);
					var suffix        = canBeNullable ? "OrNull" : null;

					// use standard-compatible aggregates
					// https://github.com/ClickHouse/ClickHouse/pull/16123
					if (suffix != null && func.IsAggregate && _providerOptions.UseStandardCompatibleAggregates)
					{
						return new SqlFunction(func.Type, func.Name.ToLowerInvariant() + suffix, isAggregate: true, func.NullabilityType, canBeNullable, func.Parameters)
						{
							DoNotOptimize = func.DoNotOptimize,
						};
					}

					break;
				}
				case PseudoFunctions.TO_LOWER              : return func.WithName("lowerUTF8");
				case PseudoFunctions.TO_UPPER              : return func.WithName("upperUTF8");
				case PseudoFunctions.LENGTH                : return func.WithName("lengthUTF8");

				case PseudoFunctions.TRY_CONVERT           : // toTypeOrNull
				case PseudoFunctions.TRY_CONVERT_OR_DEFAULT: // coalesce(toTypeOrNull, defaultValue)
				{
					var toTypeExpr   = func.Parameters[0];

					DbDataType toType;
					if (toTypeExpr is SqlDataType sqlDataType)
					{
						toType = sqlDataType.Type;
						if (toType.DataType == DataType.Undefined && toType.SystemType.IsNullableOrReferenceType)
						{
							sqlDataType = MappingSchema.GetDataType(toType.SystemType.UnwrapNullableType());
							toType      = sqlDataType.Type;
						}
					}
					else if (toTypeExpr.SystemType == null)
					{
						throw new LinqToDBException($"Missing conversion function definition to type '{toTypeExpr}'");
					}
					else
					{
						sqlDataType = MappingSchema.GetDataType(toTypeExpr.SystemType);
						toType      = sqlDataType.Type;
					}

					return MakeConversion(func.Parameters[2], toType, true, string.Equals(func.Name, PseudoFunctions.TRY_CONVERT_OR_DEFAULT, System.StringComparison.Ordinal) ? func.Parameters[3] : null);
				}
			}

			return base.ConvertSqlFunction(func);
		}

		ISqlExpression MakeConversion(ISqlExpression expression, DbDataType toType, bool isTry, ISqlExpression? defaultValue)
		{
			if (ShouldSkipCast(expression, toType))
				return expression;

			var value        = expression;
			var suffix       = isTry ? "OrNull" : null;

			if (ClickHouseConvertFunctions.TryGetValue(toType.DataType, out var name))
			{
				switch (toType.DataType)
				{
					// special cases: String(N)
					case DataType.VarChar:
					case DataType.NVarChar:
					{
						// skip Try[OrDefault] as toString always succeed

						// if converting from FixedString - just trim trailing \0s
						var valueType = QueryHelper.GetDbDataType(value, MappingSchema);
						return valueType.DataType switch
						{
							DataType.Char or DataType.NChar or DataType.Binary =>
								new SqlFunction(
									toType, "trim", canBeNull: true,
									new SqlExpression(
										toType,
										"TRAILING '\x00' FROM {0}",
										Precedence.Primary,
										SqlFlags.None,
										ParametersNullabilityType.IfAnyParameterNullable,
										value
									)
								),
							_ => new SqlCastExpression(value, toType, null, true),
						};
					}

					case DataType.Decimal32:
					case DataType.Decimal64:
					case DataType.Decimal128:
					case DataType.Decimal256:
					{
						// toDecimalX(S)
						ISqlExpression newFunc = suffix == null
							? new SqlCastExpression(value, toType, null, true)
							: new SqlFunction(toType, name + suffix,
								value,
								new SqlValue((byte)(toType.Scale ?? ClickHouseMappingSchema.DEFAULT_DECIMAL_SCALE)));

						if (defaultValue != null)
							newFunc = (ISqlExpression)Visit(new SqlCoalesceExpression(newFunc, defaultValue));

						return newFunc;
					}

					case DataType.DateTime64:
					{
						// toDateTime64(S)

						ISqlExpression newFunc = suffix == null
							? new SqlCastExpression(value, toType, null, true)
							: new SqlFunction(toType, name + suffix,
								value,
								new SqlValue((byte)(toType.Precision ?? ClickHouseMappingSchema.DEFAULT_DATETIME64_PRECISION)));

						if (defaultValue != null)
							newFunc = (ISqlExpression)Visit(new SqlCoalesceExpression(newFunc, defaultValue));

						return newFunc;
					}

					// default call template
					default:
					{
						ISqlExpression newFunc = suffix == null
							? new SqlCastExpression(value, toType, null, true)
							: new SqlFunction(toType, name + suffix, true, value);

						if (defaultValue != null)
							newFunc = (ISqlExpression)Visit(new SqlCoalesceExpression(newFunc, defaultValue));

						return newFunc;
					}
				}
			}

			// don't uncomment - exception works as nice guard against typing issues
			//if (toType.DataType == DataType.Variant)
			//	return expression;

			throw new LinqToDBException($"Missing conversion function definition to type '{toType}'");
		}

		protected override ISqlExpression WrapColumnExpression(ISqlExpression expr)
		{
			if (ShouldSkipCast(expr, QueryHelper.GetDbDataType(expr, MappingSchema)))
			{
				return expr;
			}

			return base.WrapColumnExpression(expr);
		}

		static bool ShouldSkipCast(ISqlExpression expr, DbDataType toDataType)
		{
			return expr is SqlValue { Value: null } sqlValue
				&& toDataType.DataType is DataType.Interval
					or DataType.IntervalSecond
					or DataType.IntervalMinute
					or DataType.IntervalHour
					or DataType.IntervalDay
					or DataType.IntervalWeek
					or DataType.IntervalMonth
					or DataType.IntervalQuarter
					or DataType.IntervalYear;
		}

		/// <summary>
		/// <c>NTILE</c> alone, and by way of the frame rather than the ordering: unordered, the window defaults to a
		/// frame ClickHouse will not accept for it (<c>Unsupported window frame type for function 'NTILE'</c>).
		/// Giving it a sort key restores the default frame it wants.
		/// </summary>
		protected override bool IsWindowOrderByRequired(SqlExtendedFunction func)
			=> base.IsWindowOrderByRequired(func)
				|| func.FunctionName is "NTILE";
	}
}
