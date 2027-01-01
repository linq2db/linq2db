using System;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.SQLite
{
	public class SQLiteSqlExpressionConvertVisitor : SqlExpressionConvertVisitor
	{
		public SQLiteSqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		protected override bool ConcatRequiresExplicitStringCast => false;
		// a ulong is stored as INTEGER, which divides as an integer
		protected override bool DividesUnsignedNatively          => true;
		protected override bool CoalesceMixesNumberAndText       => true;

		/// <inheritdoc />
		public override bool CanLowerIntervalDifference => true;

		/// <summary>
		/// <c>julianday</c> returns a double, and a Julian day number today is around 2460000 - so one unit in the
		/// last place is about 47 microseconds. The millisecond is the finest quantum that survives that, whatever
		/// the column holds.
		/// </summary>
		public override SqlIntervalUnit IntervalResolution => SqlIntervalUnit.Millisecond;

		/// <summary>
		/// Elapsed ticks from the Julian day difference, resolved to the millisecond.
		/// </summary>
		/// <remarks>
		/// SQLite has no date type: values are text, and <c>julianday</c> is the only way to do arithmetic on them.
		/// It returns a double whose spacing at present-day dates is around fifty microseconds, so the millisecond
		/// it is rounded to is the finest unit that comes back exact - and it is also the resolution SQLite date
		/// arithmetic already works at, since <c>strftime</c>'s <c>%f</c> emits three fractional digits and
		/// <c>AddTicks</c> has always lost anything below that.
		/// <para>
		/// Rounding rather than truncating for the same reason: the true value is a whole number of milliseconds,
		/// and the error is far below half of one, so the nearest is the exact one.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			var doubleType = Factory.GetDbDataType(typeof(double));
			var longType   = Factory.GetDbDataType(typeof(long));

			var days         = Factory.Sub(doubleType, JulianDay(element.End), JulianDay(element.Start));
			var milliseconds = Factory.Function(doubleType, "Round", Factory.Multiply(doubleType, days, (double)(TimeSpan.TicksPerDay / TimeSpan.TicksPerMillisecond)));

			return Factory.Multiply(longType, Factory.Cast(milliseconds, longType, true), TimeSpan.TicksPerMillisecond);
		}

		/// <inheritdoc />
		/// <remarks>
		/// Lowered below without going through <c>FinestDateUnit</c>: the shift spends the same Julian-day
		/// arithmetic as <see cref="ElapsedTicks"/>, in reverse, so it needs no day/second/sub-second
		/// decomposition of its own.
		/// </remarks>
		public override bool CanLowerIntervalShift => true;

		/// <summary>
		/// Shifts through <c>julianday</c> arithmetic at millisecond resolution, then back through <c>strftime</c>
		/// in the same text format this provider writes a <see cref="DateTime"/> literal in.
		/// </summary>
		/// <remarks>
		/// <paramref name="element"/>'s interval is either an already-known tick count or a still-unlowered
		/// difference/part node - either way it is spent as a number of ticks here, and the recursive <c>Visit</c>
		/// this method's result goes through lowers whatever of that remains, exactly as <see cref="ElapsedTicks"/>
		/// does for the read direction.
		/// <para>
		/// A <see cref="DateTimeOffset"/> is not shifted. <c>julianday</c> reads it as UTC and <c>strftime</c> writes
		/// the result back with no offset, which one SQLite provider reads as local time and the other cannot read
		/// at all, so it is left to be refused by name.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			if (Factory.GetDbDataType(element.Temporal).SystemType.ToUnderlying() == typeof(DateTimeOffset))
				return null;

			var doubleType = Factory.GetDbDataType(typeof(double));
			var longType   = Factory.GetDbDataType(typeof(long));
			var stringType = Factory.GetDbDataType(typeof(string));

			var ticks         = element.IsSubtract ? Factory.Multiply(longType, element.Interval, -1L) : element.Interval;
			var milliseconds  = Factory.Function(doubleType, "Round",
				Factory.Multiply(doubleType, Factory.Cast(ticks, doubleType, true), 1.0 / TimeSpan.TicksPerMillisecond));
			var days          = Factory.Multiply(doubleType, milliseconds, 1.0 / 86_400_000.0);
			var shiftedJulian = Factory.Add(doubleType, JulianDay(element.Temporal), days);

			// The result carries a time of day even when the date it started from did not, so it is not typed as a
			// date: a comparison would read both sides through Date() and drop the time the shift added. Built from
			// the CLR type, because a mapped DbType of Date marks it as a date just as well.
			var resultType = new DbDataType(Factory.GetDbDataType(element.Temporal).SystemType, DataType.DateTime);

			return Factory.Function(resultType, "Strftime", Factory.Value(stringType, "%Y-%m-%d %H:%M:%f"), shiftedJulian);
		}

		ISqlExpression JulianDay(ISqlExpression date)
		{
			return Factory.Function(Factory.GetDbDataType(typeof(double)), "JulianDay", date);
		}

		// a REAL division made by the "/" arm below is floating too, although it is typed as the decimal it computes
		static bool IsFloating(ISqlExpression expression)
		{
			return expression.SystemType?.IsFloatingPointType == true
				|| expression is SqlBinaryExpression { Operation: "/", Expr1: SqlCastExpression { IsMandatory: true } cast } && cast.SystemType.IsFloatingPointType;
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			return element.Operation switch
			{
				// (a + b) - (a & b) * 2
				"^" => Sub(
						Add(element.Expr1, element.Expr2, element.SystemType),
						Mul(new SqlBinaryExpression(element.SystemType, element.Expr1, "&", element.Expr2), 2),
						element.SystemType
					),

				// SQLite divides two INTEGER storage values as integers, and NUMERIC affinity - a Decimal column or a
				// CAST(x AS Decimal) - stores a whole number as INTEGER, so a decimal division would drop its fraction
				// (#5611). A REAL dividend makes it a real division; a float operand already is one.
				"/" when element.SystemType?.IsFloatType == true && !IsFloating(element.Expr1) && !IsFloating(element.Expr2) =>
					new SqlBinaryExpression(element.Type, Factory.Cast(element.Expr1, Factory.GetDbDataType(typeof(double)), true), "/", element.Expr2, element.Precedence),

				_ => base.ConvertSqlBinaryExpression(element),
			};
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			// SQLite has no CharIndex with a start position: INSTR searches the tail that begins there
			if (func is { Name: "CharIndex", Parameters: [var substring, var str, var start] })
			{
				var tail = new SqlFunction(MappingSchema.GetDbDataType(typeof(string)), "Substr", str, start);

				return PositionFromStart(func.Type, new SqlFunction(func.Type, "INSTR", tail, substring), start);
			}

			return base.ConvertSqlFunction(func);
		}

		public override ISqlPredicate ConvertSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			var like = ConvertSearchStringPredicateViaLike(predicate);

			if (predicate.CaseSensitive.EvaluateBoolExpression(EvaluationContext) == true)
			{
				SqlPredicate.ExprExpr? subStrPredicate = null;

				switch (predicate.Kind)
				{
					case SqlPredicate.SearchString.SearchKind.StartsWith:
					{
						subStrPredicate =
							new SqlPredicate.ExprExpr(
								new SqlFunction(
									MappingSchema.GetDbDataType(typeof(string)),
									"Substr",
									predicate.Expr1,
									new SqlValue(1),
									Factory.Length(predicate.Expr2)
								),
								SqlPredicate.Operator.Equal,
								predicate.Expr2, null);

						break;
					}

					case SqlPredicate.SearchString.SearchKind.EndsWith:
					{
						subStrPredicate =
							new SqlPredicate.ExprExpr(
								new SqlFunction(
									MappingSchema.GetDbDataType(typeof(string)),
									"Substr",
									predicate.Expr1,
									new SqlUnaryExpression(
										typeof(int),
										Factory.Length(predicate.Expr2), SqlUnaryOperation.Negation,
										Precedence.Unary
									)
								),
								SqlPredicate.Operator.Equal,
								predicate.Expr2, null);

						break;
					}
					case SqlPredicate.SearchString.SearchKind.Contains:
					{
						subStrPredicate =
							new SqlPredicate.ExprExpr(
								new SqlFunction(MappingSchema.GetDbDataType(typeof(int)), "InStr", predicate.Expr1, predicate.Expr2),
								SqlPredicate.Operator.Greater,
								new SqlValue(0), null);

						break;
					}

				}

				if (subStrPredicate != null)
				{
					var result = new SqlSearchCondition(predicate.IsNot, canBeUnknown: null,
						like,
						subStrPredicate.MakeNot(predicate.IsNot));

					return result;
				}
			}

			return like;
		}

		private static bool IsDateTime(DbDataType dbDataType)
		{
			if (dbDataType.DataType
					is DataType.Date
					or DataType.Time
					or DataType.DateTime
					or DataType.DateTime2
					or DataType.DateTimeOffset
					or DataType.SmallDateTime
					or DataType.Timestamp)
				return true;

			if (dbDataType.DataType != DataType.Undefined)
				return false;

			return IsDateTime(dbDataType.SystemType);
		}

		private static bool IsDateTime(Type type)
		{
			return    type    == typeof(DateTime)
			          || type == typeof(DateTimeOffset)
			          || type == typeof(DateTime?)
			          || type == typeof(DateTimeOffset?);
		}

		public override IQueryElement ConvertExprExprPredicate(SqlPredicate.ExprExpr predicate)
		{
			var leftType  = QueryHelper.GetDbDataType(predicate.Expr1, MappingSchema);
			var rightType = QueryHelper.GetDbDataType(predicate.Expr2, MappingSchema);

			if (IsDateTime(leftType) || IsDateTime(rightType))
			{
				// A date compared with a timestamp is compared as a timestamp whichever side it is on, so the time part
				// is not dropped.
				var dateType = IsDateTime(leftType) && !(IsDateDataType(leftType, "Date") && IsDateTime(rightType) && rightType.DataType != DataType.Time)
					? leftType
					: rightType;
				var expr1 = GetActualExpr(predicate.Expr1);
				if (expr1 is not (SqlCastExpression or SqlFunction { DoNotOptimize: true }))
				{
					var left = PseudoFunctions.MakeMandatoryCast(predicate.Expr1, dateType, null);
					predicate = new SqlPredicate.ExprExpr(left, predicate.Operator, predicate.Expr2, predicate.UnknownAsValue);
				}
				else if (IsDateComparedAsTimestamp(leftType, dateType))
				{
					predicate = new SqlPredicate.ExprExpr(ToTimestamp(predicate.Expr1, dateType), predicate.Operator, predicate.Expr2, predicate.UnknownAsValue);
				}

				var expr2 = GetActualExpr(predicate.Expr2);
				if (expr2 is not (SqlCastExpression or SqlFunction { DoNotOptimize: true }))
				{
					var right = PseudoFunctions.MakeMandatoryCast(predicate.Expr2, dateType, null);
					predicate = new SqlPredicate.ExprExpr(predicate.Expr1, predicate.Operator, right, predicate.UnknownAsValue);
				}
				else if (IsDateComparedAsTimestamp(rightType, dateType))
				{
					predicate = new SqlPredicate.ExprExpr(predicate.Expr1, predicate.Operator, ToTimestamp(predicate.Expr2, dateType), predicate.UnknownAsValue);
				}
			}

			return base.ConvertExprExprPredicate(predicate);

			// A side already rendered as Date(...) is not cast again, so it is brought to the timestamp text form here.
			static bool IsDateComparedAsTimestamp(DbDataType exprType, DbDataType dateType)
			{
				return IsDateDataType(exprType, "Date")
					&& IsDateTime(dateType)
					&& !IsDateDataType(dateType, "Date")
					&& dateType.DataType != DataType.Time;
			}

			static ISqlExpression GetActualExpr(ISqlExpression expr)
			{
				expr = QueryHelper.UnwrapNullablity(expr);

				if (expr is SelectQuery selectQuery && selectQuery.Select.Columns.Count == 1)
				{
					expr = selectQuery.Select.Columns[0].Expression;
				}

				return expr;
			}
		}

		static ISqlExpression ToTimestamp(ISqlExpression expr, DbDataType dateType)
		{
			return new SqlFunction(dateType, "strftime", ParametersNullabilityType.SameAsSecondParameter, new SqlValue("%Y-%m-%d %H:%M:%f"), expr) { DoNotOptimize = true };
		}

		/// <summary>
		/// A date computed from a column is brought to the timestamp text form beside an IN list, as in a comparison:
		/// the values keep their own <see cref="DateTime"/> type there, and SQLite compares the two as text. A value that
		/// is itself a date, such as a date column, is brought to the same form.
		/// </summary>
		protected internal override IQueryElement VisitInListPredicate(SqlPredicate.InList predicate)
		{
			var newElement = base.VisitInListPredicate(predicate);

			if (newElement is SqlPredicate.InList inList)
			{
				var type = QueryHelper.GetDbDataType(inList.Expr1, MappingSchema);

				if (IsDateDataType(type, "Date") && IsDateTime(type.SystemType) && !QueryHelper.IsStoredColumn(inList.Expr1))
				{
					var timestampType = type.WithDataType(DataType.DateTime);

					// parameters are bound as timestamp text already, and a captured collection must stay a parameter
					var values = inList.Values.ConvertAll(v => v is not SqlParameter && IsDateDataType(QueryHelper.GetDbDataType(v, MappingSchema), "Date") ? ToTimestamp(v, timestampType) : v);

					return new SqlPredicate.InList(ToTimestamp(inList.Expr1, timestampType), inList.WithNull, inList.IsNot, values);
				}
			}

			return newElement;
		}

		/// <summary>
		/// A BETWEEN over dates is written as its two comparisons, which <see cref="ConvertExprExprPredicate"/> brings to one
		/// form: SQLite compares dates as text, so a BETWEEN would compare a date with a timestamp as written.
		/// </summary>
		protected internal override IQueryElement VisitBetweenPredicate(SqlPredicate.Between predicate)
		{
			var newElement = base.VisitBetweenPredicate(predicate);

			if (newElement is SqlPredicate.Between between && LowersBetween(between, MappingSchema))
				return Visit(Optimize(NotifyReplaced(QueryHelper.ConvertBetweenToComparisons(between), between)));

			return newElement;
		}

		/// <summary>
		/// Whether <paramref name="between"/> is written as its two comparisons: an operand of a date or timestamp type.
		/// </summary>
		internal static bool LowersBetween(SqlPredicate.Between between, MappingSchema mappingSchema)
		{
			return IsDateOrTimestamp(QueryHelper.GetDbDataType(between.Expr1, mappingSchema))
				|| IsDateOrTimestamp(QueryHelper.GetDbDataType(between.Expr2, mappingSchema))
				|| IsDateOrTimestamp(QueryHelper.GetDbDataType(between.Expr3, mappingSchema));

			// A time of day stays a BETWEEN of its text: its comparisons cast it to Time, which keeps only the hour (#6410).
			static bool IsDateOrTimestamp(DbDataType dbDataType)
			{
				return IsDateTime(dbDataType) && dbDataType.DataType != DataType.Time;
			}
		}

		protected override ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			var underlying = cast.SystemType.ToUnderlying();

			if (underlying == typeof(DateTime) || underlying == typeof(DateTimeOffset)
#if SUPPORTS_DATEONLY
											   || underlying == typeof(DateOnly)
#endif
			   )
			{
				if (!(cast.Expression.TryEvaluateExpression(EvaluationContext, out var value) && value is null))
				{
					var newExpr = WrapDateTime(cast.Expression, cast.ToType);

					if (!ReferenceEquals(cast.Expression, newExpr))
						return (ISqlExpression)Visit(newExpr);
				}
			}
			else if (underlying == typeof(Guid))
			{
				// as SQLite doesn't have types - type cast expressions could result in
				// wrong affinity inferred
				// https://www.sqlite.org/datatype3.html
				return (ISqlExpression)Visit(cast.Expression);
			}

			return base.ConvertConversion(cast);
		}

		ISqlExpression WrapDateTime(ISqlExpression expression, DbDataType dbDataType)
		{
			if (IsDateTime(dbDataType))
			{
				if (expression is not (SqlCastExpression or SqlFunction { DoNotOptimize: true }))
				{
					if (IsDateDataType(dbDataType, "Date"))
						return new SqlFunction(dbDataType, "Date", expression) { DoNotOptimize = true };

					if (expression is SqlFunction { Parameters: [SqlValue { Value: "%Y-%m-%d %H:%M:%f" }, var expr] })
						expression = expr;

					return new SqlFunction(dbDataType, "strftime", ParametersNullabilityType.SameAsSecondParameter, new SqlValue("%Y-%m-%d %H:%M:%f"), expression) { DoNotOptimize = true };
				}
			}

			return expression;
		}
	}
}
