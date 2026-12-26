using System;

using LinqToDB.DataProvider.Ydb;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Ydb
{
	public class YdbSqlExpressionConvertVisitor : SqlExpressionConvertVisitor
	{
		public YdbSqlExpressionConvertVisitor(bool allowModify) : base(allowModify) { }

		/// <inheritdoc/>
		protected override bool SupportsNullInColumn => false;

		/// <summary>
		/// A decimal literal is written as a <c>Decimal</c> of its mapped type, and YQL computes a remainder beside it in
		/// that <c>Decimal</c>'s type, so the remainder is left as it is written: a cast to another <c>Decimal</c> would
		/// only make YQL refuse arithmetic over it beside a decimal column.
		/// </summary>
		internal override int? GetDecimalRemainderScale(DbDataType decimalType)
		{
			return null;
		}

		/// <inheritdoc />
		public override bool CanLowerIntervalDifference => true;

		/// <summary>
		/// Elapsed ticks from the microsecond count a YQL <c>Interval</c> casts to.
		/// </summary>
		/// <remarks>
		/// Subtracting two temporal values yields an <c>Interval</c>, and casting one to <c>Int64</c> gives the
		/// microseconds it holds - which is also the finest a YDB timestamp stores, so scaling to ticks loses
		/// nothing. The subtraction has to carry the interval type, or the cast reads as a no-op between two
		/// <c>Int64</c> values and is pruned.
		/// </remarks>
		protected override ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			var longType     = Factory.GetDbDataType(typeof(long));
			var intervalType = Factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval);

			var microseconds = Factory.Cast(Factory.Sub(intervalType, element.End, element.Start), longType, true);

			return Factory.Multiply(longType, microseconds, TimeSpan.TicksPerMillisecond / 1000);
		}

		/// <inheritdoc />
		/// <remarks>
		/// Lowered below without going through <c>FinestDateUnit</c>: YQL adds a native <c>Interval</c> to a
		/// <c>Timestamp</c>/<c>Datetime</c> directly, the same interval type <see cref="ElapsedTicks"/> already
		/// reads a difference through.
		/// </remarks>
		public override bool CanLowerIntervalShift => true;

		/// <summary>
		/// Shifts by building a YQL <c>Interval</c> from the tick count (microsecond resolution - YDB's own) and
		/// adding it natively.
		/// </summary>
		/// <remarks>
		/// A <see cref="DateTime"/> is cast to <c>Timestamp</c> first, whatever its mapping declares: adding an
		/// interval keeps the type of the date, and a <c>Date</c> or a <c>Datetime</c> hold no time of day and no
		/// fraction of a second respectively, while a column of either mapped as a plain <see cref="DateTime"/> is not
		/// declared as one. The target is built from the CLR type, so a mapped <c>DbType</c> does not render the cast
		/// as the type it was meant to leave. The wide types go to <c>Timestamp64</c> instead: a <c>Timestamp</c> would
		/// not hold their range, while a <c>Date32</c> or a <c>Datetime64</c> would drop the time as the narrow ones do.
		/// <para>
		/// The sum is optional in YQL, even over two values that cannot be absent, and an optional cannot be written
		/// to a column that is not nullable. So it is cast to its own type, which the builder unwraps wherever the
		/// value cannot be null.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			var longType     = Factory.GetDbDataType(typeof(long));
			var intervalType = Factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Interval);

			var ticks        = element.IsSubtract ? Factory.Multiply(longType, element.Interval, -1L) : element.Interval;
			var microseconds = Factory.Div(longType, ticks, TimeSpan.TicksPerMillisecond / 1000);
			var interval     = Factory.Function(intervalType, "DateTime::IntervalFromMicroseconds", microseconds);

			var temporal     = element.Temporal;
			var temporalType = Factory.GetDbDataType(temporal);

			if (temporalType.SystemType.ToUnderlying() == typeof(DateTime))
			{
				temporalType = new DbDataType(temporalType.SystemType, IsWide(temporal) ? DataType.Timestamp64 : DataType.DateTime2);
				temporal     = Factory.Cast(temporal, temporalType, true);
			}

			return Factory.Cast(Factory.Add(temporalType, temporal, interval), temporalType, true);
		}

		/// <summary>
		/// A zoned value cannot be materialised, so a value converted to a zone cannot be produced. Reading the wall
		/// clock in a zone and attaching a zone to a wall clock can, through <c>DateTime::Split</c>.
		/// </summary>
		public override bool CanLowerTimeZoneConversion(SqlTimeZoneConversionKind kind)
			=> kind != SqlTimeZoneConversionKind.ConvertZone;

		/// <remarks>
		/// The wall clock a zoned value shows is relabelled as GMT before it is made a timestamp again, and an
		/// attached value has its zone removed, which leaves the instant in UTC: nothing zoned reaches a reader.
		/// A zone name is taken as a <c>String</c> only - a <c>Utf8</c> one, which a string is written and bound
		/// as, fails with <c>Failed to convert type: Utf8 to Uint16</c> - so it is cast. A wide value splits into a
		/// 64-bit time structure, which only the 64-bit constructors take, and stays wide. Each result is optional in
		/// YQL, as a shifted value is, so it is cast to its own type for the reason
		/// <see cref="LowerTemporalArithmetic"/> gives.
		/// </remarks>
		protected override ISqlExpression? LowerTimeZoneConversion(SqlTimeZoneConversionExpression element)
		{
			var wide   = IsWide(element.Value);
			var suffix = wide ? "64" : "";
			var type   = wide ? element.Type.WithDataType(DataType.Timestamp64) : element.Type;

			var lowered = element.Kind switch
			{
				SqlTimeZoneConversionKind.ToWallTime => ZoneConversion(type, Precedence.Primary, $"DateTime::MakeTimestamp{suffix}(DateTime::Update(DateTime::Split(AddTimezone({{0}}, CAST({{1}} AS String))), \"GMT\" AS Timezone))", element.Value, element.Zone),

				// An offset computed as an interval is taken off the wall clock, which leaves the instant.
				SqlTimeZoneConversionKind.AttachZone when element.Zone.SystemType == typeof(TimeSpan) || element.Zone.SystemType == typeof(TimeSpan?)
					=> ZoneConversion(type, Precedence.Subtraction, "{0} - {1}", element.Value, element.Zone),

				SqlTimeZoneConversionKind.AttachZone => ZoneConversion(type, Precedence.Primary, $"RemoveTimezone(DateTime::MakeTzTimestamp{suffix}(DateTime::Update(DateTime::Split({{0}}), CAST({{1}} AS String) AS Timezone)))", element.Value, element.Zone),
				_                                    => null,
			};

			return lowered == null ? null : Factory.Cast(lowered, type, true);
		}

		/// <summary>
		/// Reads a component in a zone straight off the zoned value.
		/// </summary>
		/// <remarks>
		/// Made a timestamp first, a wall clock before 1970-01-01, the start of a <c>Timestamp</c>, would be empty. Not
		/// the day of the year, which YDB counts wrong there. <c>AddTimezone</c> answers NULL for an unknown zone, so over
		/// a value that cannot be NULL it is unwrapped, which fails the query instead.
		/// </remarks>
		protected internal override IQueryElement VisitSqlFunction(SqlFunction element)
		{
			if (element is
				{
					Name: "DateTime::GetYear" or "DateTime::GetMonth" or "DateTime::GetDayOfMonth" or "DateTime::GetWeekOfYearIso8601" or "DateTime::GetDayOfWeek"
						or "DateTime::GetHour" or "DateTime::GetMinute" or "DateTime::GetSecond" or "DateTime::GetMillisecondOfSecond",
					Parameters: [var wallClock],
				}
				&& QueryHelper.UnwrapNullablity(wallClock) is SqlTimeZoneConversionExpression { Kind: SqlTimeZoneConversionKind.ToWallTime } conversion)
			{
				var canBeNull = conversion.Value.CanBeNullable(NullabilityContext)
					|| (QueryHelper.UnwrapNullablity(conversion.Zone) is not (SqlValue or SqlParameter) && conversion.Zone.CanBeNullable(NullabilityContext));

				var zoned = canBeNull
					? "AddTimezone({0}, CAST({1} AS String))"
					: "Unwrap(AddTimezone({0}, CAST({1} AS String)))";

				var component = new SqlFunction(
					element.Type,
					element.Name,
					element.Flags,
					element.NullabilityType,
					element.CanBeNullNullable,
					ZoneConversion(conversion.Type, Precedence.Primary, zoned, conversion.Value, conversion.Zone));

				return Visit(Optimize(NotifyReplaced(component, element)));
			}

			return base.VisitSqlFunction(element);
		}

		/// <summary>
		/// Whether a shifted value is one of the 64-bit date types.
		/// </summary>
		/// <remarks>
		/// A shift or a time zone conversion is lowered before its operand, so the operand may still be such a node,
		/// typed by the CLR mapping alone - as are the interval the member translator adds to a date and the date it
		/// rebuilds from a split one. Its wideness is that of the value it shifts, converts or rebuilds in turn: the
		/// inner node lowers to a <c>Timestamp64</c> for a wide value, which a cast to <c>Timestamp</c> or a narrow
		/// constructor here would not take.
		/// </remarks>
		bool IsWide(ISqlExpression temporal)
		{
			var unwrapped = QueryHelper.UnwrapNullablity(temporal);

			if (unwrapped is SqlTemporalArithmeticExpression inner)
				return IsWide(inner.Temporal);

			if (unwrapped is SqlTimeZoneConversionExpression conversion)
				return IsWide(conversion.Value);

			if (unwrapped is SqlBinaryExpression { Operation: "+" or "-" } binary)
				return IsWide(binary.Expr1) || IsWide(binary.Expr2);

			if (unwrapped is SqlColumn column)
				return IsWide(column.Expression);

			if (SplitValue(unwrapped) is { } split)
				return IsWide(split);

			return IsWideDateType(Factory.GetDbDataType(temporal));
		}

		/// <summary>
		/// The value whose <c>DateTime::Split</c> the expression truncates, shifts or rebuilds, the way the member
		/// translator spells <c>.Date</c> and a calendar shift.
		/// </summary>
		static ISqlExpression? SplitValue(ISqlExpression expression)
		{
			return expression switch
			{
				SqlFunction { Name: "DateTime::Split" } split => split.Parameters[0],
				SqlFunction { Name: "DateTime::MakeTimestamp" or "DateTime::StartOfDay" or "DateTime::ShiftMonths" or "DateTime::ShiftYears" } function
					=> SplitValue(function.Parameters[0]),
				_ => null,
			};
		}

		/// <summary>
		/// Whether the type is one of the 64-bit date types, whose range only a <c>Timestamp64</c> holds to the microsecond.
		/// </summary>
		/// <remarks>
		/// Asked of the <c>DbType</c> too: a <see cref="DateTime"/> declared through it alone -
		/// <c>[Column(DbType = "Timestamp64")]</c> - is otherwise typed as a plain timestamp.
		/// </remarks>
		static bool IsWideDateType(DbDataType type)
		{
			if (type.DataType is DataType.Date32 or DataType.DateTime64 or DataType.Timestamp64)
				return true;

			return type.DbType != null
				&& (type.DbType.StartsWith("Date32",      StringComparison.OrdinalIgnoreCase)
				||  type.DbType.StartsWith("Datetime64",  StringComparison.OrdinalIgnoreCase)
				||  type.DbType.StartsWith("Timestamp64", StringComparison.OrdinalIgnoreCase));
		}

		// YQL has no NULLIF builtin. Keep the CASE WHEN a = b THEN NULL ELSE a END form (which YDB
		// supports) instead of folding it to NULLIF.
		protected override bool SupportsNullIf => false;

		// YQL's `||` auto-coerces non-string operands to text, so explicit CAST(x AS String) on
		// concat operands is redundant. Omit it for cleaner SQL (like the other `||` providers).
		protected override bool ConcatRequiresExplicitStringCast => false;

		#region (I)LIKE https://ydb.tech/docs/en/yql/reference/syntax/expressions#check-match

		protected static string[] YdbLikeCharactersToEscape = {"%", "_"};

		public override string[] LikeCharactersToEscape => YdbLikeCharactersToEscape;

		// escape value literal should have String type
		public override ISqlExpression CreateLikeEscapeCharacter() => new SqlValue(new DbDataType(typeof(string), DataType.VarBinary), LikeEscapeCharacter);

		public override ISqlPredicate ConvertSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			var searchPredicate = ConvertSearchStringPredicateViaLike(predicate);

			// use ILIKE for case-insensitive search
			if (false == predicate.CaseSensitive.EvaluateBoolExpression(EvaluationContext) && searchPredicate is SqlPredicate.Like likePredicate)
			{
				searchPredicate = new SqlPredicate.Like(likePredicate.Expr1, likePredicate.IsNot, likePredicate.Expr2, likePredicate.Escape, "ILIKE");
			}

			return searchPredicate;
		}

		#endregion

		// YQL's IN requires a single-column source. A row-valued IN-subquery projects N columns
		// ("(a, b) IN (SELECT c1, c2 ...)"), which YDB rejects ("expecting single column table source").
		// Fold the projection into one tuple column ("(a, b) IN (SELECT (c1, c2) ...)") - the form YQL
		// accepts, since the left side is already a row. The correlated-EXISTS rewrite the base would use
		// is unavailable here (YDB doesn't support correlated subqueries).
		protected internal override IQueryElement VisitInSubQueryPredicate(SqlPredicate.InSubQuery predicate)
		{
			if (!predicate.DoNotConvert
				&& QueryHelper.UnwrapNullablity(predicate.Expr1) is SqlRowExpression
				&& predicate.SubQuery.Select.Columns.Count > 1)
			{
				var subQuery = predicate.SubQuery.CloneQuery();

				var values = new ISqlExpression[subQuery.Select.Columns.Count];
				for (var i = 0; i < values.Length; i++)
					values[i] = subQuery.Select.Columns[i].Expression;

				subQuery.Select.Columns.Clear();
				subQuery.Select.Columns.Add(new SqlColumn(subQuery, new SqlRowExpression(values)));

				return Visit(new SqlPredicate.InSubQuery(predicate.Expr1, predicate.IsNot, subQuery, predicate.DoNotConvert));
			}

			return base.VisitInSubQueryPredicate(predicate);
		}

		public override ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			if (element.Operation is SqlUnaryOperation.BitwiseNegation)
			{
				var argType = QueryHelper.GetDbDataType(element.Expr, MappingSchema);
				if (!argType.IsUnsignedType())
				{
					var expr = new SqlCastExpression(element.Expr, argType.ToUnsigned(), null, false);
					return new SqlUnaryExpression(element.Type, expr, element.Operation, element.Precedence);
				}
			}

			return base.ConvertSqlUnaryExpression(element);
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			// YQL arithmetic is strict about numeric types: mixing a floating-point operand with a
			// Decimal operand (e.g. CAST(x AS Double) / Decimal('15')) is rejected. Align by casting
			// the Decimal side to Double.
			if (element.Operation is "+" or "-" or "*" or "/" or "%")
			{
				var aligned = AlignFloatingDecimal(element);
				if (!ReferenceEquals(aligned, element))
					return Visit(Optimize(aligned));
			}

			switch (element.Operation)
			{
				case "+" when element.Type.DataType
					is DataType.Binary
					or DataType.VarBinary
					or DataType.Blob:
				{
					return new SqlBinaryExpression(element.SystemType, element.Expr1, "||", element.Expr2, element.Precedence);
				}

				case "&" or "|" or "^":
				{
					var expr1Type = QueryHelper.GetDbDataType(element.Expr1, MappingSchema);
					var expr2Type = QueryHelper.GetDbDataType(element.Expr2, MappingSchema);
					var expr1     = expr1Type.IsUnsignedType() ? element.Expr1 : new SqlCastExpression(element.Expr1, expr1Type.ToUnsigned(), null, false);
					var expr2     = expr2Type.IsUnsignedType() ? element.Expr2 : new SqlCastExpression(element.Expr2, expr2Type.ToUnsigned(), null, false);

					if (expr1 != element.Expr1 || expr2 != element.Expr2)
						return new SqlBinaryExpression(element.SystemType, expr1, element.Operation, expr2, element.Precedence);

					break;
				}
			}

			return base.ConvertSqlBinaryExpression(element);
		}

		// Cast a Decimal operand to Double when the other operand is floating-point, so YQL accepts the
		// mixed-type arithmetic. (Floating/floating pairs, and Decimal/Decimal pairs with a decimal result, are left untouched.)
		SqlBinaryExpression AlignFloatingDecimal(SqlBinaryExpression element)
		{
			var t1 = QueryHelper.GetDbDataType(element.Expr1, MappingSchema);
			var t2 = QueryHelper.GetDbDataType(element.Expr2, MappingSchema);

			// by storage, not CLR type: a decimal stored as Double counted as both would have its cast to Double folded away
			// and re-enter here forever, and a double stored as Decimal counted as floating would never be cast
			static bool IsFloating(DbDataType t) => t.DataType is DataType.Double or DataType.Single;
			static bool IsDecimal (DbDataType t) => YdbMappingSchema.IsDecimalStorage(t);

			static bool IsInteger(DbDataType t)
			{
				return t.DataType
					is DataType.SByte
					or DataType.Byte
					or DataType.Int16
					or DataType.UInt16
					or DataType.Int32
					or DataType.UInt32
					or DataType.Int64
					or DataType.UInt64;
			}

			var doubleType = MappingSchema.GetDbDataType(typeof(double));

			if (IsFloating(t1) && IsDecimal(t2))
				return new SqlBinaryExpression(element.SystemType, element.Expr1, element.Operation, new SqlCastExpression(element.Expr2, doubleType, null), element.Precedence);

			if (IsDecimal(t1) && IsFloating(t2))
				return new SqlBinaryExpression(element.SystemType, new SqlCastExpression(element.Expr1, doubleType, null), element.Operation, element.Expr2, element.Precedence);

			// a double stored as Decimal beside another Decimal operand (a column, or a literal typed by one): the C# expression
			// computes in Double, while YQL Decimal arithmetic keeps the operands' scale and refuses differing Decimal types
			if (IsDecimal(t1) && IsDecimal(t2) && element.SystemType.UnwrappedNullableType is var type && (type == typeof(double) || type == typeof(float)))
				return new SqlBinaryExpression(element.SystemType, new SqlCastExpression(element.Expr1, doubleType, null), element.Operation, new SqlCastExpression(element.Expr2, doubleType, null), element.Precedence);

			// an integer widened to a Decimal beside another Decimal operand (1m / x.Int is 1m / CAST(x.Int AS Decimal(10, 0)),
			// x.Int / x.D is CAST(x.Int AS Decimal) / x.D): YQL refuses arithmetic over two different Decimal types, but takes
			// an integer beside a Decimal for *, and on the right of one for / and %, and computes in that Decimal's type. So
			// the widening is dropped there, and elsewhere the integer is cast to the other operand's type; when both operands
			// are widened integers, the narrower one is cast to the wider one's type.
			if (IsDecimal(t1) && IsDecimal(t2) && (t1.Precision != t2.Precision || t1.Scale != t2.Scale))
			{
				var integer1 = WidenedInteger(element.Expr1);
				var integer2 = WidenedInteger(element.Expr2);

				if (element.Operation is "+" or "-")
				{
					if (integer2 != null && (integer1 == null || (t2.Precision ?? 0) <= (t1.Precision ?? 0)))
						return new SqlBinaryExpression(element.SystemType, element.Expr1, element.Operation, new SqlCastExpression(integer2, t1, null), element.Precedence);

					if (integer1 != null)
						return new SqlBinaryExpression(element.SystemType, new SqlCastExpression(integer1, t2, null), element.Operation, element.Expr2, element.Precedence);
				}
				else
				{
					if (integer2 != null)
						return new SqlBinaryExpression(element.SystemType, element.Expr1, element.Operation, integer2, element.Precedence);

					if (integer1 != null)
					{
						var left = element.Operation is "*" ? integer1 : new SqlCastExpression(integer1, t2, null);

						return new SqlBinaryExpression(element.SystemType, left, element.Operation, element.Expr2, element.Precedence);
					}
				}
			}

			// a bare integer beside a Decimal: YQL refuses it as the widened one above (x.D - x.Int fails with "Cannot substract
			// type Decimal(22,9) and Int32"), so it is cast to the Decimal's type where the widened one is
			if (IsDecimal(t1) && IsInteger(t2) && element.Operation is "+" or "-")
				return new SqlBinaryExpression(element.SystemType, element.Expr1, element.Operation, new SqlCastExpression(element.Expr2, t1, null), element.Precedence);

			if (IsInteger(t1) && IsDecimal(t2) && element.Operation is not "*")
				return new SqlBinaryExpression(element.SystemType, new SqlCastExpression(element.Expr1, t2, null), element.Operation, element.Expr2, element.Precedence);

			return element;
		}

		// The integer a CAST to a Decimal of scale 0 widens, or null for any other expression.
		ISqlExpression? WidenedInteger(ISqlExpression expression)
		{
			if (expression is SqlCastExpression { ToType: { DataType: DataType.Decimal, Scale: null or 0 } } cast
				&& QueryHelper.GetDbDataType(cast.Expression, MappingSchema).SystemType.UnwrapNullableType() is { IsEnum: false, IsIntegerType: true })
			{
				return cast.Expression;
			}

			return null;
		}

		// The mapping schema writes a date narrow, from 1970-01-01, as whatever type it is mapped to except the wide Date32 and,
		// for a DateTime or DateTimeOffset only, Datetime64 and Timestamp64, which hold 0001-01-01.
		public override ISqlExpression ConvertDefaultValue(SqlDefaultValueExpression expression)
		{
			var wide    = expression.Type.DataType is DataType.Date32
				|| expression.Value is DateTime or DateTimeOffset && expression.Type.DataType is DataType.DateTime64 or DataType.Timestamp64;
			var lowered = (wide ? null : RaiseDefaultDate(expression, new DateTime(1970, 1, 1)))
				?? base.ConvertDefaultValue(expression);

			// DateTz writes a DateTimeOffset through LocalDateTime, which moves with the time zone.
			return lowered is SqlValue { Value: DateTimeOffset dateTimeOffset } && expression.Type.DataType == DataType.DateTz
				? new SqlValue(expression.Type.WithSystemType(typeof(DateTime)), dateTimeOffset.DateTime)
				: lowered;
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			// Math::Floor/Ceil/Trunc are Double-only. For a Decimal argument, route through Double and
			// cast the result back to the argument's Decimal type (ConvertConversion turns the
			// Double->Decimal cast into the CAST(CAST(x AS Text) AS Decimal(p,s)) round-trip).
			if (func.Name is "Math::Floor" or "Math::Ceil" or "Math::Trunc" && func.Parameters.Length == 1)
			{
				var argType = QueryHelper.GetDbDataType(func.Parameters[0], MappingSchema);
				if (argType.DataType == DataType.Decimal || argType.SystemType.UnwrappedNullableType == typeof(decimal))
				{
					var doubleType = MappingSchema.GetDbDataType(typeof(double));
					var applied    = new SqlFunction(doubleType, func.Name, func.CanBeNull, new SqlCastExpression(func.Parameters[0], doubleType, null));

					return (ISqlExpression)Visit(Optimize(new SqlCastExpression(applied, argType, null)));
				}
			}

			// A 64-bit value splits into a 64-bit time structure, which only the 64-bit constructor takes.
			if (func is { Name: "DateTime::MakeTimestamp" } && SplitValue(func) is { } split && IsWide(split))
				return new SqlFunction(new DbDataType(func.Type.SystemType, DataType.Timestamp64), "DateTime::MakeTimestamp64", func.Flags, func.NullabilityType, func.CanBeNullNullable, func.Parameters);

			return func.Name switch
			{
				PseudoFunctions.TO_LOWER => func.WithName("Unicode::ToLower"),
				PseudoFunctions.TO_UPPER => func.WithName("Unicode::ToUpper"),
				PseudoFunctions.REPLACE  => func.WithName("Unicode::ReplaceAll"),

				_                        => base.ConvertSqlFunction(func),
			};
		}

		protected override ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			// string -> Datetime/Timestamp: YQL CAST accepts only ISO-8601 with the 'T'/'Z' markers; the
			// conventional 'yyyy-MM-dd HH:mm:ss' linq2db emits casts to an empty Optional that Unwrap then
			// fails on ("Failed to unwrap empty optional"). Rewrite to ISO (space -> 'T', append 'Z') and parse
			// with DateTime::ParseIso8601 + Make*. We avoid CAST (its string-source would re-enter
			// ConvertConversion) and the curried DateTime::Parse(fmt)(value) (evaluated as a callable, it breaks
			// with "unresolved argument" when reused in a nested / Coalesce context such as a subquery filter).
			// Date is left to the base CAST (it accepts a bare 'yyyy-MM-dd'); only date+time has the space.
			var makeFunction = cast.ToType.DataType switch
			{
				DataType.DateTime                             => "DateTime::MakeDatetime",
				DataType.DateTime2 or DataType.DateTimeOffset => "DateTime::MakeTimestamp",
				_                                             => null,
			};

			if (makeFunction != null
				&& QueryHelper.GetDbDataType(cast.Expression, MappingSchema).SystemType.UnwrappedNullableType == typeof(string))
			{
				var stringType = MappingSchema.GetDbDataType(typeof(string));
				var canBeNull  = cast.Expression.CanBeNullable(NullabilityContext);

				var iso = new SqlConcatExpression(
					true,
					new SqlFunction(stringType, "Unicode::ReplaceAll", canBeNull, cast.Expression, new SqlValue(stringType, " "), new SqlValue(stringType, "T")),
					new SqlValue(stringType, "Z"));

				var parsed = new SqlFunction(cast.ToType, "DateTime::ParseIso8601", canBeNull, iso);

				return new SqlFunction(cast.ToType, makeFunction, canBeNull, parsed);
			}

			// string -> Interval (Time): YQL CAST(string AS Interval) parses only ISO-8601 durations ('PT..');
			// the conventional 'H:MM:SS' silently casts to a zero Interval. Split on ':' and sum the parts as
			// seconds. SplitToList/ListSkip/ListHead avoid raw list indexing; a strptime parse is unusable here
			// because the hour is unpadded (DateTimeValue.Hour) and %H rejects a single digit.
			if (cast.ToType.DataType is DataType.Time or DataType.Interval
				&& QueryHelper.GetDbDataType(cast.Expression, MappingSchema).SystemType.UnwrappedNullableType == typeof(string))
			{
				var stringType = MappingSchema.GetDbDataType(typeof(string));
				var intType    = MappingSchema.GetDbDataType(typeof(int));
				var canBeNull  = cast.Expression.CanBeNullable(NullabilityContext);

				SqlFunction Split()        => new SqlFunction(stringType, "Unicode::SplitToList", canBeNull, cast.Expression, new SqlValue(stringType, ":"));
				ISqlExpression Component(int index)
				{
					var element = index == 0
						? new SqlFunction(stringType, "ListHead", canBeNull, Split())
						: new SqlFunction(stringType, "ListHead", canBeNull, new SqlFunction(stringType, "ListSkip", canBeNull, Split(), new SqlValue(intType, index)));

					return new SqlCastExpression(element, intType, null);
				}

				var seconds = new SqlBinaryExpression(intType,
					new SqlBinaryExpression(intType,
						new SqlBinaryExpression(intType, Component(0), "*", new SqlValue(intType, 3600), Precedence.Multiplicative),
						"+",
						new SqlBinaryExpression(intType, Component(1), "*", new SqlValue(intType, 60), Precedence.Multiplicative),
						Precedence.Additive),
					"+",
					Component(2),
					Precedence.Additive);

				return new SqlFunction(cast.ToType, "DateTime::IntervalFromSeconds", canBeNull, seconds);
			}

			// YQL has no direct floating-point -> Decimal cast: CAST(<Double/Float> AS Decimal(p,s))
			// fails with a type-annotation error. Route it through a string, which YDB accepts:
			// CAST(CAST(x AS Text) AS Decimal(p,s)).
			if (cast.ToType.DataType == DataType.Decimal
				|| cast.ToType.SystemType.UnwrappedNullableType == typeof(decimal))
			{
				var fromType = QueryHelper.GetDbDataType(cast.Expression, MappingSchema);
				var fromSys  = fromType.SystemType.UnwrappedNullableType;

				if ((fromType.DataType is DataType.Double or DataType.Single
					|| fromSys == typeof(double) || fromSys == typeof(float))
					&& !YdbMappingSchema.IsDecimalStorage(fromType))
				{
					var stringType = MappingSchema.GetDbDataType(typeof(string)).WithDataType(DataType.NVarChar);
					var viaString  = new SqlCastExpression(cast.Expression, stringType, null);

					return new SqlCastExpression(viaString, cast.ToType, cast.FromType, cast.IsMandatory);
				}
			}

			// YQL CAST(<Decimal> AS <integer>) rounds half-to-even, but C# (int)decimal truncates toward zero.
			// The value is truncated in Decimal first: a Double holds every integer only up to 2^53. A Decimal with
			// no integer digits truncates to 0, which Double gets exactly, and without parametrized Decimal types
			// the Decimal casts below cannot be expressed, so both keep the Double route.
			if (cast.ToType.SystemType.UnwrappedNullableType.IsIntegerType)
			{
				var fromType = QueryHelper.GetDbDataType(cast.Expression, MappingSchema);

				if (YdbMappingSchema.IsDecimalStorage(fromType))
				{
					var scale     = fromType.Scale     ?? YdbMappingSchema.DEFAULT_DECIMAL_SCALE;
					var precision = fromType.Precision ?? YdbMappingSchema.DEFAULT_DECIMAL_PRECISION;

					// already integral, and what a truncated value re-enters this visitor as
					if (scale == 0)
						return base.ConvertConversion(cast);

					var truncated = scale < precision && DataOptions.FindOrDefault(YdbOptions.Default).UseParametrizedDecimal
						? TruncateDecimal(cast.Expression, fromType)
						: new SqlCastExpression(cast.Expression, MappingSchema.GetDbDataType(typeof(double)), null);

					return base.ConvertConversion(new SqlCastExpression(truncated, cast.ToType, cast.FromType, cast.IsMandatory));
				}
			}

			return base.ConvertConversion(cast);
		}

		// The scale-dropping CAST rounds half-to-even, so a result it moved away from zero is stepped back by one.
		// The value passes through Decimal(35,1) first, as YQL refuses a CAST from Decimal(P,P), which a computed value
		// can be, to Decimal(35,0); scale 1 keeps 34 integer digits, more than any Int64. That cast can round, but the
		// result still lands on one of the value's two neighbouring integers, so comparing it with the value itself
		// (YQL compares Decimals of different types) still picks the truncation. The casts are mandatory, since they are
		// the truncation itself, and their types carry no DbType, which would be rendered in their place. They are typed decimal
		// even for a double stored as Decimal, whose CLR type would send them through Text and their arithmetic to Double.
		ISqlExpression TruncateDecimal(ISqlExpression value, DbDataType fromType)
		{
			var wideType = new DbDataType(typeof(decimal), DataType.Decimal, null, fromType.Length, YdbMappingSchema.MAX_DECIMAL_PRECISION, 1);
			var intType  = new DbDataType(typeof(decimal), DataType.Decimal, null, fromType.Length, YdbMappingSchema.MAX_DECIMAL_PRECISION, 0);

			var wide    = Factory.Cast(value,   wideType, true);
			var rounded = Factory.Cast(wide,    intType,  true);
			var back    = Factory.Cast(rounded, wideType, true);
			var zero    = Factory.Value(wideType, 0m);
			var one     = Factory.Value(intType,  1m);

			return Factory.Condition(
				Factory.SearchCondition()
					.AddGreater(value, zero, CompareNulls.LikeSql)
					.AddGreater(back, value, CompareNulls.LikeSql),
				Factory.Sub(intType, rounded, one),
				Factory.Condition(
					Factory.SearchCondition()
						.AddLess(value, zero, CompareNulls.LikeSql)
						.AddLess(back, value, CompareNulls.LikeSql),
					Factory.Add(intType, rounded, one),
					rounded));
		}

		protected override ISqlExpression ConvertSqlCaseExpression(SqlCaseExpression element)
		{
			// ELSE required
			if (element.ElseExpression == null)
				return new SqlCaseExpression(element.Type, element.Cases, new SqlValue(element.Type, null));

			return base.ConvertSqlCaseExpression(element);
		}
	}
}
