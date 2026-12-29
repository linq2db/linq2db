using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Oracle
{
	public class OracleSqlExpressionConvertVisitor : SqlExpressionConvertVisitor
	{
		public OracleSqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		// A zone-less literal beside a TIMESTAMP WITH TIME ZONE column is converted in the session's zone (and a DateTime one is first
		// moved by ToUniversalTime), so the default of a DateTime mapped to DateTimeOffset is written with its offset.
		public override ISqlExpression ConvertDefaultValue(SqlDefaultValueExpression expression)
		{
			return expression.Value is DateTime dateTime && expression.Type.DataType == DataType.DateTimeOffset
				? new SqlValue(expression.Type.WithSystemType(typeof(DateTimeOffset)), new DateTimeOffset(dateTime.Ticks, TimeSpan.Zero))
				: base.ConvertDefaultValue(expression);
		}

		/// <summary>
		/// Oracle's <c>TRUNC</c> already is truncation toward zero, the semantic the base composes <c>FLOOR</c>
		/// and <c>CEILING</c> to reach - and Oracle spells the second one <c>CEIL</c>, so that composition does
		/// not even parse here.
		/// </summary>
		protected override ISqlExpression TruncateDivide(ISqlExpression value, long divisor)
		{
			var longType = Factory.GetDbDataType(typeof(long));

			return Factory.Function(longType, "Trunc", Factory.Div(longType, value, Factory.Value(longType, divisor)));
		}

		/// <inheritdoc />
		public override bool CanLowerIntervalDifference => true;

		/// <summary>
		/// The operands are narrowed to six fractional digits before they are subtracted, so a component below the
		/// microsecond is identically zero rather than merely imprecise, and is declined instead.
		/// </summary>
		/// <remarks>
		/// <see cref="AsTimestamp"/> casts to <see cref="DataType.DateTime2"/> with no precision, which renders as a
		/// bare <c>timestamp</c> - six digits - so the sub-microsecond tick cannot survive the subtraction whatever
		/// the column holds. Declaring the floor makes the member fall back to .NET, which answers it from the two
		/// dates, rather than depending on what the driver happens to round-trip.
		/// </remarks>
		public override SqlIntervalUnit IntervalResolution => SqlIntervalUnit.Microsecond;

		/// <summary>
		/// Elapsed ticks summed field by field out of the interval two timestamps subtract to.
		/// </summary>
		/// <remarks>
		/// Both operands are cast to <c>timestamp</c> first: subtracting Oracle <c>date</c> values yields a number
		/// of days instead, and a date carries no fraction of a second to lose. Field by field rather than through
		/// the day count, because that count is a floating number of days and cannot carry a tick over a long
		/// range - the same reason the existing <c>DateDiff</c> lowering decomposes its millisecond form.
		/// <para>
		/// Fields of a negative interval are all negative, so the sum needs no sign handling.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			var longType   = Factory.GetDbDataType(typeof(long));
			var doubleType = Factory.GetDbDataType(typeof(double));
			var elapsed    = Factory.Sub(Factory.GetDbDataType(typeof(TimeSpan)), AsTimestamp(element.End), AsTimestamp(element.Start));

			var seconds = Factory.Cast(
				Factory.Function(doubleType, "Round",
					Factory.Multiply(doubleType, Extract("Second", elapsed, doubleType), (double)TimeSpan.TicksPerSecond)),
				longType, true);

			return Factory.Add(longType, WholeField(elapsed, "Day", TimeSpan.TicksPerDay),
				Factory.Add(longType, WholeField(elapsed, "Hour", TimeSpan.TicksPerHour),
					Factory.Add(longType, WholeField(elapsed, "Minute", TimeSpan.TicksPerMinute), seconds)));
		}

		/// <inheritdoc />
		/// <remarks>
		/// Lowered below without going through <c>FinestDateUnit</c>: Oracle adds a native <c>INTERVAL DAY TO
		/// SECOND</c> to a timestamp directly, built from the tick count through <c>NUMTODSINTERVAL</c>.
		/// </remarks>
		public override bool CanLowerIntervalShift => true;

		/// <summary>
		/// Shifts by the whole days and the seconds left over, each through <c>NUMTODSINTERVAL</c>, added natively.
		/// </summary>
		/// <remarks>
		/// Split in two because <c>NUMTODSINTERVAL</c> refuses an amount of 2<sup>31</sup> or more of its unit, which
		/// a second count reaches after 68 years; a day count does not reach it at all. Both parts are exact
		/// <c>NUMBER</c> arithmetic on the tick count and carry its sign, so the seconds keep their fraction down to
		/// the tick.
		/// <para>
		/// A <see cref="DateTime"/> is cast to <c>timestamp(7)</c> first, whatever its mapping declares. The result of
		/// adding an interval to a <c>date</c> is a <c>date</c>, which has no fraction of a second to keep, and a
		/// <c>date</c> column mapped as a plain <see cref="DateTime"/> is not declared as one. The cast is mandatory,
		/// so it is not dropped as a no-op for a value already believed to be a timestamp, and seven digits keep the
		/// tick of a value that already is one.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			var longType     = Factory.GetDbDataType(typeof(long));
			var decimalType  = Factory.GetDbDataType(typeof(decimal));
			var stringType   = Factory.GetDbDataType(typeof(string));
			var intervalType = Factory.GetDbDataType(typeof(TimeSpan));

			var temporal     = element.Temporal;
			var temporalType = Factory.GetDbDataType(temporal);

			// Asked of the shift, which has the type a converter stores. A value stored with a time zone is added to
			// as it is: a cast to a timestamp would drop the zone, and the sum would be compared and assigned in the
			// session's.
			if (element.Type.SystemType.ToUnderlying() == typeof(DateTime) && temporalType.DataType != DataType.DateTimeOffset)
			{
				temporalType = new DbDataType(element.Type.SystemType, DataType.DateTime2, null, null, 7, null);
				temporal     = Factory.Cast(temporal, temporalType, true);
			}

			// A duration the client holds is bound or written as an interval, and is added as it stands.
			if (QueryHelper.UnwrapNullablity(element.Interval) is not SqlIntervalDifferenceExpression and { SystemType: { } amountType } && amountType.ToUnderlying() == typeof(TimeSpan))
			{
				return element.IsSubtract
					? Factory.Sub(temporalType, temporal, element.Interval)
					: Factory.Add(temporalType, temporal, element.Interval);
			}

			var ticks    = element.IsSubtract ? Factory.Multiply(longType, element.Interval, -1L) : element.Interval;
			var days     = TruncateDivide(ticks, TimeSpan.TicksPerDay);
			var seconds  = Factory.Div(decimalType, TruncateRemainder(ticks, TimeSpan.TicksPerDay), Factory.Value(decimalType, (decimal)TimeSpan.TicksPerSecond));
			var interval = Factory.Add(intervalType,
				Factory.Function(intervalType, "NumToDSInterval", days,    Factory.Value(stringType, "DAY")),
				Factory.Function(intervalType, "NumToDSInterval", seconds, Factory.Value(stringType, "SECOND")));

			return Factory.Add(temporalType, temporal, interval);
		}

		ISqlExpression WholeField(ISqlExpression elapsed, string part, long ticksPerUnit)
		{
			var longType = Factory.GetDbDataType(typeof(long));

			return Factory.Multiply(longType,
				Factory.Cast(Extract(part, elapsed, Factory.GetDbDataType(typeof(double))), longType, true),
				ticksPerUnit);
		}

		/// <summary>
		/// <c>EXTRACT</c> as a function node. Its argument uses the standard <c>field FROM value</c> form, which is
		/// not a comma-separated argument list.
		/// </summary>
		ISqlExpression Extract(string part, ISqlExpression value, DbDataType resultType)
		{
			return Factory.Function(resultType, "Extract", Factory.Expression(resultType, $"{part} From {{0}}", value));
		}

		/// <summary>
		/// Brings a temporal operand to a plain <c>TIMESTAMP</c> for elapsed-time arithmetic.
		/// </summary>
		/// <remarks>
		/// An offset-carrying operand goes through <c>SYS_EXTRACT_UTC</c> rather than a cast: casting a
		/// <c>TIMESTAMP WITH TIME ZONE</c> to <c>TIMESTAMP</c> keeps the local fields and drops the zone, so two
		/// marks denoting the same instant in different zones subtract to a non-zero interval. That is issue 5797.
		/// </remarks>
		ISqlExpression AsTimestamp(ISqlExpression value)
		{
			var type = QueryHelper.GetDbDataType(value, MappingSchema);

			if (type.DataType == DataType.DateTimeOffset)
				return Factory.Function(type.WithDataType(DataType.DateTime2), "Sys_Extract_Utc", value);

			return Factory.Cast(value, Factory.GetDbDataType(typeof(DateTime)).WithDataType(DataType.DateTime2));
		}

		/// <summary>
		/// Oracle carries a real <c>TIMESTAMP WITH TIME ZONE</c>, so all three directions are expressible.
		/// </summary>
		public override bool CanLowerTimeZoneConversion(SqlTimeZoneConversionKind kind) => true;

		/// <summary>
		/// Oracle's grammar takes no bind in the zone position: <c>AT TIME ZONE :p</c> raises ORA-02000 while the
		/// same statement with a literal answers. Measured, not inferred.
		/// </summary>
		public override bool RequiresConstantTimeZone => true;

		protected override ISqlExpression? LowerTimeZoneConversion(SqlTimeZoneConversionExpression element)
		{
			var zonedType     = Factory.GetDbDataType(typeof(DateTimeOffset));
			var timestampType = new DbDataType(typeof(DateTime), DataType.DateTime2, null, null, 7, null);

			// FROM_TZ takes only a TIMESTAMP: a DATE operand raises ORA-00932, and a bare TIMESTAMP keeps six digits.
			var wallClock = Factory.Cast(element.Value, timestampType, true);

			// Oracle takes a fixed offset wherever a zone name goes, in AT TIME ZONE and in FROM_TZ alike, so only the
			// spelling differs from the named case below.
			if (TryGetZoneOffset(element.Zone, out var offset))
			{
				var asText = Factory.Value(offset);

				if (element.Kind == SqlTimeZoneConversionKind.ConvertZone)
					return ZoneConversion(zonedType, Precedence.Primary, "({0} AT TIME ZONE {1})", element.Value, asText);

				if (element.Kind == SqlTimeZoneConversionKind.AttachZone)
					return Factory.Function(zonedType, "From_Tz", wallClock, asText);
			}

			return element.Kind switch
			{
				// FROM_TZ builds an offset-carrying value out of a plain TIMESTAMP and a zone.
				SqlTimeZoneConversionKind.AttachZone
					=> Factory.Function(zonedType, "From_Tz", wallClock, element.Zone),

				SqlTimeZoneConversionKind.ConvertZone
					=> ZoneConversion(zonedType, Precedence.Primary, "({0} AT TIME ZONE {1})", element.Value, element.Zone),

				// Mandatory: without the cast the result stays offset-carrying and ToWallTime would silently mean
				// ConvertZone.
				_ => Factory.Cast(
					ZoneConversion(zonedType, Precedence.Primary, "({0} AT TIME ZONE {1})", element.Value, element.Zone),
					timestampType,
					true),
			};
		}

		#region LIKE

		protected static readonly string[] OracleLikeCharactersToEscape = ["%", "_"];

		public override string[] LikeCharactersToEscape => OracleLikeCharactersToEscape;

		#endregion

		public override IQueryElement ConvertExprExprPredicate(SqlPredicate.ExprExpr predicate)
		{
			var (a, op, b, withNull) = predicate;

			// We want to modify comparisons involving "" as Oracle treats "" as null

			// Comparisons to a literal constant "" are always converted to IS [NOT] NULL (same as == null or == default)
			if (op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual)
			{
				if (QueryHelper.UnwrapNullablity(a) is SqlValue { Value: string { Length: 0 } })
					return new SqlPredicate.IsNull(SqlNullabilityExpression.ApplyNullability(b, true), isNot: op == SqlPredicate.Operator.NotEqual);
				if (QueryHelper.UnwrapNullablity(b) is SqlValue { Value: string { Length: 0 } })
					return new SqlPredicate.IsNull(SqlNullabilityExpression.ApplyNullability(a, true), isNot: op == SqlPredicate.Operator.NotEqual);
			}

			// CompareNulls.LikeSql compiles as-is, no change
			// CompareNulls.LikeSqlExceptParameters sniffs parameters to == and != and replaces by IS [NOT] NULL
			// CompareNulls.LikeClr (withNull) always handles nulls.
			// Note: LikeClr sometimes generates `withNull: null` expressions, in which case it works the
			//       same way as LikeSqlExceptParameters (for backward compatibility).

			if (withNull != null
				|| (DataOptions.LinqOptions.CompareNulls != CompareNulls.LikeSql
					&& op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual))
			{
				if (Oracle11SqlOptimizer.IsTextType(b, MappingSchema)                   &&
				    b.TryEvaluateExpressionForServer(EvaluationContext, out var bValue) &&
					bValue is string { Length: 0 })
				{
					return CompareToEmptyString(a, op);
				}

				if (Oracle11SqlOptimizer.IsTextType(a, MappingSchema)                   &&
				    a.TryEvaluateExpressionForServer(EvaluationContext, out var aValue) &&
					aValue is string { Length: 0 })
				{
					return CompareToEmptyString(b, InvertDirection(op));
				}
			}

			return base.ConvertExprExprPredicate(predicate);

			static ISqlPredicate CompareToEmptyString(ISqlExpression x, SqlPredicate.Operator op)
			{
				return op switch
				{
					SqlPredicate.Operator.NotGreater     or
					SqlPredicate.Operator.LessOrEqual    or
					SqlPredicate.Operator.Equal          => new SqlPredicate.IsNull(SqlNullabilityExpression.ApplyNullability(x, true), isNot: false),
					SqlPredicate.Operator.NotLess        or
					SqlPredicate.Operator.Greater        or
					SqlPredicate.Operator.NotEqual       => new SqlPredicate.IsNull(SqlNullabilityExpression.ApplyNullability(x, true), isNot: true),
					SqlPredicate.Operator.GreaterOrEqual => new SqlPredicate.ExprExpr(
						// Always true
						new SqlValue(1), SqlPredicate.Operator.Equal, new SqlValue(1), unknownAsValue: null),
					SqlPredicate.Operator.Less           => new SqlPredicate.ExprExpr(
						// Always false
						new SqlValue(1), SqlPredicate.Operator.Equal, new SqlValue(0), unknownAsValue: null),
					// Overlaps doesn't operate on strings
					_ => throw new InvalidOperationException(),
				};
			}

			static SqlPredicate.Operator InvertDirection(SqlPredicate.Operator op)
			{
				return op switch 
				{
					SqlPredicate.Operator.NotEqual       or 
					SqlPredicate.Operator.Equal          => op,
					SqlPredicate.Operator.Greater        => SqlPredicate.Operator.Less,
					SqlPredicate.Operator.GreaterOrEqual => SqlPredicate.Operator.LessOrEqual,
					SqlPredicate.Operator.Less           => SqlPredicate.Operator.Greater,
					SqlPredicate.Operator.LessOrEqual    => SqlPredicate.Operator.GreaterOrEqual,
					SqlPredicate.Operator.NotGreater     => SqlPredicate.Operator.NotLess,
					SqlPredicate.Operator.NotLess        => SqlPredicate.Operator.NotGreater,
					// Overlaps doesn't operate on strings
					_ => throw new InvalidOperationException(),
				};
			}
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			return element.Operation switch
			{
				"%" => new SqlFunction(element.Type, "MOD", element.Expr1, element.Expr2),
				"&" => new SqlFunction(element.Type, "BITAND", element.Expr1, element.Expr2),

				// (a + b) - BITAND(a, b)
				"|" => Sub(
						Add(element.Expr1, element.Expr2, element.SystemType),
						new SqlFunction(element.Type, "BITAND", element.Expr1, element.Expr2),
					element.SystemType
				),

				// (a + b) - BITAND(a, b) * 2
				"^" => Sub(
						Add(element.Expr1, element.Expr2, element.SystemType),
						Mul(new SqlFunction(element.Type, "BITAND", element.Expr1, element.Expr2), 2),
					element.SystemType
				),

				_ => base.ConvertSqlBinaryExpression(element),
			};
		}

		public override ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			if (element.Operation is SqlUnaryOperation.BitwiseNegation)
				return new SqlBinaryExpression(element.Type, new SqlValue(-1), "-", element.Expr);

			return base.ConvertSqlUnaryExpression(element);
		}

		public override ISqlExpression ConvertSqlExpression(SqlExpression element)
		{
			if (element.Expr.StartsWith("To_Number(To_Char(", StringComparison.Ordinal) && element.Expr.EndsWith(", 'FF'))", StringComparison.Ordinal))
				return Div(new SqlExpression(element.Type, element.Expr.Replace("To_Number(To_Char(", "to_Number(To_Char(", StringComparison.Ordinal), element.Parameters), 1000);

			return base.ConvertSqlExpression(element);
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			return func switch
			{
				{
					Name: "CharIndex",
					Parameters: [var p0, var p1],
					Type: var type,
				} => new SqlFunction(type, "InStr", p1, p0),

				{
					Name: "CharIndex",
					Parameters: [var p0, var p1, var p2],
					Type: var type,
				} => new SqlFunction(type, "InStr", p1, p0, p2),

				_ => base.ConvertSqlFunction(func),
			};
		}

		public override ISqlExpression ConvertCoalesce(SqlCoalesceExpression element)
		{
			if (MappingSchema.HasInconsistentCharset(element.Expressions))
			{
				// The charset fix goes into a new node: on a Transform pass the element handed to
				// this visitor is the query's cached statement, and a write reaching it corrupts
				// every later render, including the remote path.
				var expressions = new ISqlExpression[element.Expressions.Length];
				var replaced    = false;

				for (var i = 0; i < element.Expressions.Length; i++)
				{
					expressions[i] = MappingSchema.FixCharset(element.Expressions[i]);
					replaced      |= !ReferenceEquals(expressions[i], element.Expressions[i]);
				}

				if (replaced)
					return base.ConvertCoalesce(new SqlCoalesceExpression(expressions));
			}

			return base.ConvertCoalesce(element);
		}

		// Oracle's `||` auto-coerces non-string operands — explicit CAST is redundant.
		protected override bool ConcatRequiresExplicitStringCast => false;

		public override ISqlExpression ConvertConcat(SqlConcatExpression element)
		{
			// On Oracle `''` IS NULL, so the base `Coalesce(x, '')` wrap (added when
			// PreserveNull=false to match C# null-as-empty semantics) is functionally a
			// no-op AND introduces ORA-12704 character-set mismatches when wrapping
			// NVARCHAR operands (`''` defaults to CHAR_CS, conflicts with NCHAR_CS).
			// Oracle's native `||` already treats NULL operands as empty for non-all-null
			// concats — equivalent to C# null-as-empty for everything except the all-null
			// case (which yields NULL on Oracle, vs `""` in C#; the well-known empty=NULL
			// quirk is already accommodated by tests via the EmptyAsNullConcat helper).
			// Skip the Coalesce wrap and let `||` emission handle the rest.

			if (element.Expressions.Length == 1)
				return element.Expressions[0];

			return element;
		}

		protected override ISqlExpression ConvertSqlCondition(SqlConditionExpression element)
		{
			if (MappingSchema.HasInconsistentCharset([element.TrueValue, element.FalseValue]))
			{
				return new SqlConditionExpression(
					element.Condition,
					MappingSchema.FixCharset(element.TrueValue),
					MappingSchema.FixCharset(element.FalseValue));
			}

			return base.ConvertSqlCondition(element);
		}

		protected internal override IQueryElement VisitSqlValuesTable(SqlValuesTable element)
		{
			// A VALUES column mixing VARCHAR2 and NVARCHAR2 rows raises ORA-12704, so the charset
			// has to be unified per column. The affected columns are collected first so the fix can
			// be applied according to the visit mode: on a Transform pass the element belongs to the
			// query's cached statement, which is re-rendered on every execution and by the remote
			// path, so a write reaching it surfaces as a failure in some later render.
			List<int>? inconsistent = null;

			if (element.Rows?.Count > 1)
			{
				for (var i = 0; i < element.Rows[0].Count; i++)
				{
					if (MappingSchema.HasInconsistentCharset(element.Rows.Select(r => r[i])))
						(inconsistent ??= new List<int>()).Add(i);
				}
			}

			if (inconsistent == null)
				return base.VisitSqlValuesTable(element);

			switch (GetVisitMode(element))
			{
				// Nothing to rewrite when only inspecting.
				case VisitMode.ReadOnly:
					return base.VisitSqlValuesTable(element);

				// We own this element, so an in-place fix is licensed.
				case VisitMode.Modify:
				{
					foreach (var row in element.Rows!)
						foreach (var i in inconsistent)
							row[i] = MappingSchema.FixCharset(row[i]);

					return base.VisitSqlValuesTable(element);
				}
			}

			var newRows = new List<List<ISqlExpression>>(element.Rows!.Count);

			foreach (var row in element.Rows)
			{
				var newRow = new List<ISqlExpression>(row);

				foreach (var i in inconsistent)
					newRow[i] = MappingSchema.FixCharset(newRow[i]);

				newRows.Add(newRow);
			}

			var newTable = new SqlValuesTable(element.Source, element.ValueBuilders, CopyFields(element.Fields), newRows);

			return NotifyReplaced(base.VisitSqlValuesTable(newTable), element);
		}

		protected override ISqlExpression ConvertSqlCaseExpression(SqlCaseExpression element)
		{
			var expressions = element.Cases.Select(c => c.ResultExpression);
			if (element.ElseExpression is {} elseCase)
				expressions = expressions.Append(elseCase);

			if (MappingSchema.HasInconsistentCharset(expressions))
			{
				var cases = element.Cases.MapList(x =>
				{
					var caseExpr = x.ResultExpression;
					var fixedExpr = MappingSchema.FixCharset(caseExpr);
					return ReferenceEquals(caseExpr, fixedExpr) ? x : new SqlCaseExpression.CaseItem(x.Condition, fixedExpr);
				});

				var elseExpr = element.ElseExpression is {} expr ? MappingSchema.FixCharset(expr) : null;

				return new SqlCaseExpression(element.Type, cases, elseExpr);
			}

			return base.ConvertSqlCaseExpression(element);
		}

		protected override ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			var ftype = cast.SystemType.ToUnderlying();

			var toType       = cast.ToType;
			var argument     = cast.Expression;
			var argumentType = QueryHelper.GetDbDataType(argument, MappingSchema);

			if (ftype == typeof(DateTime) || ftype == typeof(DateTimeOffset)
#if SUPPORTS_DATEONLY
				|| ftype == typeof(DateOnly)
#endif
			   )
			{
				if (IsTimeDataType(toType))
				{
					if (argument.SystemType == typeof(string))
						return argument;

					return new SqlFunction(cast.Type, "To_Char", argument, new SqlValue("HH24:MI:SS"));
				}

				if (IsDateDataType(toType, "Date"))
				{
					if (argument.SystemType!.ToUnderlying() == typeof(DateTime)
						|| argument.SystemType!.ToUnderlying() == typeof(DateTimeOffset))
					{
						return new SqlFunction(cast.Type, "Trunc", argument, new SqlValue("DD"));
					}

					if (argument.SystemType == typeof(string))
						return new SqlFunction(cast.Type, "TO_DATE", argument, new SqlValue("YYYY-MM-DD"));
				}

				if (argument.ElementType == QueryElementType.SqlParameter && argumentType.Equals(toType))
					return argument;

				if (IsDateDataOffsetType(toType))
				{
					if (ftype == typeof(DateTimeOffset))
						return argument;

					if (argument.SystemType == typeof(string))
						return new SqlFunction(cast.Type, "TO_TIMESTAMP_TZ", argument, new SqlValue("YYYY-MM-DD HH24:MI:SS"));
				}

				if (argument.SystemType == typeof(string))
					return new SqlFunction(cast.Type, "TO_TIMESTAMP", argument, new SqlValue("YYYY-MM-DD HH24:MI:SS"));
			}
			else if (ftype == typeof(string))
			{
				var stype = argument.SystemType!.ToUnderlying();
				var format =
					stype == typeof(DateTimeOffset) ? "YYYY-MM-DD HH24:MI:SS TZH:TZM" :
					stype == typeof(DateTime)       ? "YYYY-MM-DD HH24:MI:SS" :
#if SUPPORTS_DATEONLY
					stype == typeof(DateOnly)       ? "YYYY-MM-DD" :
#endif
					null;

				if (format != null)
				{
					return new SqlFunction(
						cast.Type,
						cast.Type.DataType is DataType.NChar or DataType.NVarChar ? "To_NChar" : "To_Char",
						argument,
						new SqlValue(format));
				}
			}

			return FloorBeforeConvert(cast);
		}

		/// <summary>
		/// Every ranking function, plus <c>LAG</c>/<c>LEAD</c>, plus any frame - all of them <c>ORA-30485: missing
		/// ORDER BY expression in the window specification</c>. Unlike SQL Server, Oracle is content to leave
		/// <c>FIRST_VALUE</c>/<c>LAST_VALUE</c> unordered, and an unframed aggregate is unconstrained.
		/// </summary>
		protected override bool IsWindowOrderByRequired(SqlExtendedFunction func)
			=> base.IsWindowOrderByRequired(func)
				|| func.FrameClause != null
				|| IsOrderDependentWindowFunction(func.FunctionName)
				|| func.FunctionName is "NTILE";
	}
}
