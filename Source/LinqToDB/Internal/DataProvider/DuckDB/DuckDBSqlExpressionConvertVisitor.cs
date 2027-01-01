using System;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.DuckDB
{
	public class DuckDBSqlExpressionConvertVisitor(bool allowModify) : SqlExpressionConvertVisitor(allowModify)
	{
		protected override bool SupportsNullInColumn             => false;
		protected override bool ConcatRequiresExplicitStringCast => false;
		protected override bool HasNativeUnsignedIntegers        => true;

		/// <summary>
		/// <c>TIMESTAMPTZ</c> keeps the instant and nothing else, so DuckDB cannot produce a value bearing a target
		/// zone's offset - the same shape as PostgreSQL. The other two directions are the ones a component or a
		/// wall-clock reading in a named zone needs.
		/// </summary>
		public override bool CanLowerTimeZoneConversion(SqlTimeZoneConversionKind kind)
			=> kind != SqlTimeZoneConversionKind.ConvertZone;

		protected override ISqlExpression? LowerTimeZoneConversion(SqlTimeZoneConversionExpression element)
		{
			// One operator, told apart by the operand's type: over a TIMESTAMP it yields TIMESTAMPTZ, over a
			// TIMESTAMPTZ it yields TIMESTAMP. The node's Type is the result type, never the operand's.
			var value = TypeParameter(element.Value);

			return element.Kind switch
			{
				// A fixed offset is taken off the wall clock and the result read as UTC: DuckDB has no AT TIME ZONE
				// over an interval.
				SqlTimeZoneConversionKind.AttachZone when element.Zone.SystemType == typeof(TimeSpan) || element.Zone.SystemType == typeof(TimeSpan?)
					=> ZoneConversion(Factory.GetDbDataType(typeof(DateTimeOffset)), Precedence.Primary, "(({0} - {1}) AT TIME ZONE 'UTC')", value, element.Zone),

				SqlTimeZoneConversionKind.AttachZone => AtTimeZone(Factory.GetDbDataType(typeof(DateTimeOffset))),
				SqlTimeZoneConversionKind.ToWallTime => AtTimeZone(Factory.GetDbDataType(typeof(DateTime)).WithDataType(DataType.DateTime2)),
				_                                    => null,
			};

			ISqlExpression AtTimeZone(DbDataType resultType)
				=> ZoneConversion(resultType, Precedence.Primary, "({0} AT TIME ZONE {1})", value, element.Zone);
		}

		/// <summary>
		/// <c>~</c> of an unsigned member stored as a signed integer is signed. Masked in a wider type, because
		/// <c>CAST</c> refuses to turn a negative value into an unsigned one.
		/// </summary>
		public override ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			var systemType = element.SystemType?.ToUnderlying();

			if (element.Operation is not SqlUnaryOperation.BitwiseNegation
				|| (systemType != typeof(uint) && systemType != typeof(ulong))
				|| !ReadsSignedStorage(element.Expr))
			{
				return base.ConvertSqlUnaryExpression(element);
			}

			var mask = Factory.Value(Factory.GetDbDataType(typeof(ulong)), systemType == typeof(uint) ? uint.MaxValue : ulong.MaxValue);

			return new SqlExpression(element.Type, "CAST(~CAST({0} AS HUGEINT) & {1} AS {2})", Precedence.Primary, ParametersNullabilityType.IfAnyParameterNullable, element.Expr, mask, new SqlDataType(Factory.GetDbDataType(systemType)));
		}

		/// <summary>
		/// <c>//</c>, DuckDB's integer division - its <c>/</c> produces a double even between two integers.
		/// </summary>
		protected override ISqlExpression? IntegerDivide(DbDataType type, ISqlExpression dividend, ISqlExpression divisor)
		{
			return new SqlBinaryExpression(type, dividend, "//", divisor, Precedence.Multiplicative);
		}

		/// <inheritdoc />
		public override bool CanLowerIntervalDifference => true;

		/// <summary>
		/// Elapsed ticks from <c>date_diff</c> at microsecond resolution.
		/// </summary>
		/// <remarks>
		/// A DuckDB timestamp holds microseconds, so the count is exact and scaling it to ticks - ten of them to
		/// the microsecond - loses nothing. Taken through the count rather than DuckDB's own <c>INTERVAL</c>,
		/// because an interval carries months and days alongside the microseconds and only the count is a single
		/// number.
		/// </remarks>
		protected override ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			var longType     = Factory.GetDbDataType(typeof(long));
			var microseconds = Factory.Function(longType, "Date_Diff",
				Factory.Value(Factory.GetDbDataType(typeof(string)), "microsecond"), TypeParameter(element.Start), TypeParameter(element.End));

			return Factory.Multiply(longType, microseconds, TimeSpan.TicksPerMillisecond / 1000);
		}

		/// <summary>
		/// A parameter operand cast to its own type; any other operand as it is.
		/// </summary>
		/// <remarks>
		/// DuckDB types a parameter from the call it appears in, and against a <c>TIMESTAMP</c> column the overloads
		/// of <c>date_diff</c> leave it undecided. It is then bound as text, which the driver produces from the
		/// <see cref="DateTime"/> in the client's culture - <c>1/10/2026 8:15:30 AM</c> - and DuckDB refuses to read
		/// that as a timestamp.
		/// </remarks>
		ISqlExpression TypeParameter(ISqlExpression operand)
		{
			if (QueryHelper.UnwrapNullablity(operand) is SqlParameter)
				return Factory.Cast(operand, Factory.GetDbDataType(operand), true);

			return operand;
		}

		/// <inheritdoc />
		/// <remarks>Lowered below without going through <c>FinestDateUnit</c>, which the default reads.</remarks>
		public override bool CanLowerIntervalShift => true;

		/// <summary>
		/// Shifts by an interval built from the microsecond count, which is what DuckDB stores.
		/// </summary>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			var longType = Factory.GetDbDataType(typeof(long));

			// Through the truncating divide, for the reason IntegerDivide states above: DuckDB's / produces a
			// double even between two integers, and To_Microseconds takes a BIGINT - so a tick count that is not a
			// whole number of microseconds would hand a fraction to an integer parameter.
			var microseconds = TruncateDivide(element.Interval, TimeSpan.TicksPerMillisecond / 1000);
			var interval     = Factory.Function(longType.WithDataType(DataType.Interval), "To_Microseconds", microseconds);
			var type         = Factory.GetDbDataType(element.Temporal);

			// The date is cast rather than passed through: a parameter reaches DuckDB as an untyped literal, and
			// it will not choose between the overloads of + for a string and an interval.
			var temporal = Factory.Cast(element.Temporal, type.WithDataType(DataType.DateTime2), true);

			return element.IsSubtract
				? Factory.Sub(type, temporal, interval)
				: Factory.Add(type, temporal, interval);
		}

		public override ISqlPredicate ConvertSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			var searchPredicate = ConvertSearchStringPredicateViaLike(predicate);

			if (predicate.CaseSensitive.EvaluateBoolExpression(EvaluationContext) == false
				&& searchPredicate is SqlPredicate.Like likePredicate)
			{
				return new SqlPredicate.Like(likePredicate.Expr1, likePredicate.IsNot, likePredicate.Expr2, likePredicate.Escape, "ILIKE");
			}

			return searchPredicate;
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			return element.Operation switch
			{
				"^" => new SqlExpression(element.Type, "xor({0}, {1})", Precedence.Primary, element.Expr1, element.Expr2),

				_ => base.ConvertSqlBinaryExpression(element),
			};
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			return func switch
			{
				{
					Name      : "CharIndex",
					Parameters: [var p0, var p1],
					Type      : var type,
				} => new SqlExpression(type, "Position({0} in {1})", Precedence.Primary, p0, p1),

				{
					Name      : "CharIndex",
					Parameters: [var p0, var p1, var p2],
					Type      : var type,
				} => Add<int>(
					new SqlExpression(
						type,
						"Position({0} in {1})",
						Precedence.Primary,
						p0,
						(ISqlExpression)Visit(
							new SqlFunction(MappingSchema.GetDbDataType(typeof(string)), "Substring",
								p1,
								p2,
								Sub<int>(
									(ISqlExpression)Visit(
										Factory.Length(p1)),
									p2))
						)
					),
					Sub(p2, 1)
				),

				_ => base.ConvertSqlFunction(func),
			};
		}

		protected override ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			if (cast.SystemType.ToUnderlying() == typeof(bool))
			{
				if (cast.IsMandatory && cast.Expression.SystemType?.UnwrapNullableType() == typeof(bool))
				{
					// do nothing
				}
				else if (cast.Expression is not SqlSearchCondition and not SqlCaseExpression)
				{
					return ConvertBooleanToCase(cast.Expression, cast.ToType);
				}
			}

			cast = FloorBeforeConvert(cast);
			return base.ConvertConversion(cast);
		}

		/// <summary>
		/// DuckDB takes a scalar subquery as a window sort key in general, but not inside a <c>RANGE</c> frame -
		/// there it fails with <c>Serialization Error: Cannot copy BoundSubqueryExpression</c>. It runs
		/// <c>ORDER BY 1 RANGE BETWEEN 1 PRECEDING AND 2 FOLLOWING</c> happily, so the caller's own key is kept.
		/// </summary>
		/// <remarks>
		/// Keeping it is safe because DuckDB reads the integer as a constant expression rather than an output
		/// column position, unlike MySQL 8: <c>ORDER BY 99</c> is accepted with only four columns in play, and a
		/// <c>RANGE</c> frame over <c>ORDER BY 1</c> covers the whole partition instead of ordering by the first
		/// column. So the key ties every row exactly as the dropped constant did.
		/// </remarks>
		protected override bool CanWrapWindowOrderByConstant => false;
	}
}
