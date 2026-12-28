using System;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Access
{
	public class AccessSqlExpressionConvertVisitor : SqlExpressionConvertVisitor
	{
		public AccessSqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		/// <summary>
		/// Access has no <c>FLOOR</c> or <c>CEILING</c>, but its <c>Fix</c> is exactly truncation toward zero -
		/// the semantic the base composes those two functions to reach.
		/// </summary>
		/// <remarks>
		/// <c>Int</c> would be wrong here: it rounds down, so <c>Int(-2.5)</c> is -3 where CLR integer division
		/// gives -2. Access division is floating, so no cast is needed before <c>Fix</c>.
		/// </remarks>
		protected override ISqlExpression TruncateDivide(ISqlExpression value, long divisor)
		{
			var longType = Factory.GetDbDataType(typeof(long));

			return Factory.Function(longType, "Fix", Factory.Div(longType, value, Factory.Value(longType, divisor)));
		}

		/// <summary>
		/// A second is as fine as Access counts - <c>DateDiff</c> has no millisecond part at all.
		/// </summary>
		/// <remarks>
		/// The whole-unit members are still exact, because the anchor correction compares actual dates rather than
		/// trusting the count. What this limits is the fraction of a <c>Total</c> and anything below a second,
		/// which an OLE Automation date - a floating day number - could not carry reliably anyway.
		/// </remarks>
		protected override SqlIntervalUnit? FinestDateUnit => SqlIntervalUnit.Second;

		/// <summary>
		/// A second is also as fine as the measurement resolves, so a component asked for below one is identically
		/// zero rather than merely imprecise.
		/// </summary>
		/// <remarks>
		/// Access refuses such a member either way - there is no millisecond date part to extract and no tick count
		/// to divide - but where it refuses decides what a caller can do about it. Declined here, while the
		/// expression is still being built, the message names the unit and the resolution, and a projection stays
		/// free to fall back to .NET, which holds both dates and answers exactly. Left to the builder, the refusal
		/// arrives as an exception with no such escape.
		/// </remarks>
		public override SqlIntervalUnit IntervalResolution => SqlIntervalUnit.Second;

		/// <summary>
		/// Access counts seconds, and an OLE Automation date holds fractions of one, so a tick count derived from
		/// it is only good to the second - which is why the members are counted instead.
		/// </summary>
		protected override bool ElapsedTicksResolveMembers => false;

		/// <summary>
		/// And no tick count either, for the reason <see cref="ElapsedTicks"/> gives, which is what leaves a total
		/// below the resolution with nowhere to come from rather than merely quantised.
		/// </summary>
		public override bool CanMeasureDifferenceInTicks => false;

		/// <inheritdoc />
		public override bool CanLowerIntervalPart => true;

		/// <summary>
		/// No tick count from Jet or ACE at all (see <see cref="IsTickArithmeticSupported"/>).
		/// </summary>
		/// <remarks>
		/// <c>DateDiff</c> hands back a 32-bit count, and scaling seconds to ticks overflows it after about three
		/// and a half minutes - the driver answers <c>Numeric value out of range</c>. There is no wider integer to
		/// reach for, so the interval never becomes a value here and its member translator says so.
		/// </remarks>
		protected override ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			return IsTickArithmeticSupported ? base.ElapsedTicks(element) : null;
		}

		/// <summary>
		/// Whether this engine can count and shift in a unit fine enough, and wide enough, to carry a tick count - which
		/// Jet and ACE cannot, for the reasons <see cref="ElapsedTicks"/> and <see cref="LowerTemporalArithmetic"/> give.
		/// </summary>
		protected virtual bool IsTickArithmeticSupported => false;

		/// <inheritdoc />
		/// <remarks>
		/// Declared false although <see cref="FinestDateUnit"/> is named: the base implementation would spend the
		/// amount through <c>DateAdd</c>, and this provider refuses the shift outright below.
		/// </remarks>
		public override bool CanLowerIntervalShift => false;

		/// <summary>
		/// No shift by an interval on Jet or ACE either, for the reason <see cref="ElapsedTicks"/> gives.
		/// </summary>
		/// <remarks>
		/// The amount reaches a shift as a tick count whatever it was built from, and that is the one number Access
		/// cannot hold - scaling to ticks overflows its arithmetic and the driver answers <c>Numeric value out of
		/// range</c>. Refusing by name is the whole of the difference between this and a date that comes back wrong.
		/// <para>
		/// Access shifts dates perfectly well in seconds; what it cannot do is take delivery of the amount in ticks.
		/// Should a coarser hand-off ever exist, this is the override to drop.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			return IsTickArithmeticSupported ? base.LowerTemporalArithmetic(element) : null;
		}

		const string DateDiffFunction = "DateDiff";
		const string DateAddFunction  = "DateAdd";
		const string ToDoubleFunction = "CDbl";

		const int SecondsPerDay = 24 * 60 * 60;

		/// <summary>
		/// Forms a component of an elapsed difference over the last day of it rather than over the whole span.
		/// </summary>
		/// <remarks>
		/// Everything this provider counts with is 32-bit, and a component asks for all three of it: the count, the
		/// amount the correction's anchor is shifted by, and <c>MOD</c>, which coerces both operands before dividing.
		/// A second count crosses that range after about sixty-eight years - inside a human lifetime - and the last
		/// of the three takes the elapsed count whole, so no split made inside the component can help.
		/// <para>
		/// Made outside it instead. A component wraps at a divisor of a day - twenty-four hours, sixty minutes, sixty
		/// seconds - so whole days contribute nothing to it, and the same answer comes from the part of the span that
		/// is left after them. That part is under a day, which every count and every shift here holds comfortably.
		/// </para>
		/// <para>
		/// The day count has to be the elapsed one rather than the boundary one, which is the whole reason this is
		/// not simply <c>DateDiff</c>. A boundary count overshoots between an evening and the following morning, and
		/// an anchor past the end turns the remainder negative - a sign the modulo keeps, answering -20 where 40 was
		/// meant.
		/// </para>
		/// <para>
		/// An operand that can be <see langword="null"/> is replaced by a fixed date before any of this, and the result
		/// is made <see langword="null"/> from the operands themselves. Access refuses a null that <c>DateAdd</c> or
		/// <c>DateDiff</c> derived with "Data type mismatch in criteria expression" as soon as it is passed on - to the
		/// comparison the anchor correction makes, to the next count, even to <c>IS NULL</c> - while a null read from a
		/// column passes. So no count and no anchor may ever see one, whatever the unit.
		/// </para>
		/// <para>
		/// Whether an operand can be null is asked twice: of the bare operand without the query's own predicates, and
		/// in the query, which knows what an outer join makes nullable. A filter on <c>.Value</c> marks the operand as
		/// not null and carries an <c>IS NOT NULL</c> beside the member, but Access evaluates both sides of an
		/// <c>AND</c>, so the member still meets the null row. For the same
		/// reason the substitution is written with Access's own <c>IIF</c> and <c>IsNull</c> functions: a condition
		/// and an <c>IS NULL</c> would be folded back to the bare column on the strength of that predicate.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? LowerIntervalPart(SqlIntervalPartExpression element)
		{
			bool MayBeNull(ISqlExpression operand)
			{
				return operand.CanBeNullable(NullabilityContext)
					|| QueryHelper.UnwrapNullablity(operand).CanBeNullable(NullabilityContext.NonQuery);
			}

			if (QueryHelper.UnwrapNullablity(element.Interval) is SqlIntervalDifferenceExpression nullableDifference)
			{
				var startNullable = MayBeNull(nullableDifference.Start);
				var endNullable   = MayBeNull(nullableDifference.End);

				if (startNullable || endNullable)
				{
					var dateType = Factory.GetDbDataType(nullableDifference.Start);

					ISqlPredicate IsNull(ISqlExpression operand)
					{
						return Factory.IsNullPredicate(SqlNullabilityExpression.ApplyNullability(QueryHelper.UnwrapNullablity(operand), true));
					}

					// Any date would do: a result from it is discarded below.
					ISqlExpression NotNull(ISqlExpression operand, bool nullable)
					{
						if (!nullable)
							return operand;

						// Functions the optimizer leaves alone rather than a condition and an IS NULL: beside the
						// IS NOT NULL a filter on .Value carries, those are folded back to the bare column.
						return new SqlFunction(dateType, "IIF", canBeNull: false,
							new SqlFunction(Factory.GetDbDataType(typeof(bool)), "IsNull", canBeNull: false, operand) { DoNotOptimize = true },
							Factory.Value(dateType, new DateTime(1899, 12, 30)),
							operand) { DoNotOptimize = true };
					}

					var guarded = new SqlIntervalDifferenceExpression(
						NotNull(nullableDifference.Start, startNullable),
						NotNull(nullableDifference.End,   endNullable),
						nullableDifference.Type,
						nullableDifference.IntervalType);

					var lowered = LowerIntervalPart(new SqlIntervalPartExpression(guarded, element.Unit, element.Kind, element.Type, element.Within));
					if (lowered == null)
						return null;

					var eitherNull = new SqlSearchCondition(isOr: true);

					if (startNullable)
						eitherNull.Add(IsNull(nullableDifference.Start));

					if (endNullable)
						eitherNull.Add(IsNull(nullableDifference.End));

					return Factory.Condition(eitherNull, new SqlValue(element.Type.WithSystemType(element.Type.SystemType.AsNullable()), null), lowered);
				}
			}

			if (element.Kind == SqlIntervalPartKind.Component
				&& element.Unit is SqlIntervalUnit.Hour or SqlIntervalUnit.Minute or SqlIntervalUnit.Second
				&& QueryHelper.UnwrapNullablity(element.Interval) is SqlIntervalDifferenceExpression difference)
			{
				var days = IntervalLowering.ElapsedUnits(Factory, difference, SqlIntervalUnit.Day, CountDateBoundaries, ShiftDate);

				if (days != null && ShiftDate(SqlIntervalUnit.Day, days, difference.Start) is { } anchor)
				{
					var lastDay = new SqlIntervalDifferenceExpression(anchor, difference.End, difference.Type, difference.IntervalType);

					element = new SqlIntervalPartExpression(lastDay, element.Unit, element.Kind, element.Type, element.Within);
				}
			}

			return base.LowerIntervalPart(element);
		}

		protected virtual string? DatePartName(SqlIntervalUnit unit)
		{
			return unit switch
			{
				SqlIntervalUnit.Day    => "d",
				SqlIntervalUnit.Hour   => "h",
				SqlIntervalUnit.Minute => "n",
				SqlIntervalUnit.Second => "s",
				_                      => null,
			};
		}

		protected override ISqlExpression? ShiftDate(SqlIntervalUnit unit, ISqlExpression amount, ISqlExpression date)
		{
			var part = DatePartName(unit);

			return part == null
				? null
				: Factory.Function(Factory.GetDbDataType(date), DateAddFunction, Factory.Value(part), amount, date);
		}

		/// <summary>
		/// Boundary counting through <c>DateDiff</c>, whose count is a 32-bit value - so a count in seconds is taken
		/// across the sub-day remainder rather than across the whole span.
		/// </summary>
		/// <remarks>
		/// A second count reaches the 32-bit limit after about sixty-eight years, which is inside the range a person's
		/// age can reach. Past it Access answers <c>Numeric value out of range</c> instead of a number, and it does so
		/// before any cast here can widen the result - the overflow happens while Access computes the count. Counting
		/// days first and seconds only from there keeps both counts small: days stay 32-bit for any date Access can
		/// hold, and the remainder spans at most a day. Every coarser datepart is counted directly, being far from the
		/// limit - minutes reach it only after four thousand years.
		/// <para>
		/// The two counts telescope, so the split is exact rather than an approximation. <c>DateDiff</c> truncates both
		/// operands to the unit and subtracts, which makes it additive through any intermediate point, and shifting by
		/// whole days leaves the time of day alone - so the day count contributes exactly its own seconds. That holds
		/// even when the day count overshoots the end, as it does between an evening and the following morning: the
		/// remainder comes back negative by the same amount.
		/// </para>
		/// <para>
		/// <c>CDbl</c> is what keeps the product from overflowing in turn - Access multiplies in 32-bit integers and a
		/// century of days is past that once scaled to seconds. A cast to a wider integer would not do: Access has none
		/// to name, and a cast to a floating type renders as nothing here.
		/// </para>
		/// <para>
		/// Neither operand is ever <see langword="null"/> here: <see cref="LowerIntervalPart"/> replaces one that can
		/// be before counting starts.
		/// </para>
		/// <para>
		/// This provider is the only one that gets here - it is the only override of
		/// <see cref="SqlExpressionConvertVisitor.ElapsedTicksResolveMembers"/> to <see langword="false"/>, and
		/// everywhere else a member is taken from the tick count instead.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? CountDateBoundaries(SqlIntervalUnit unit, ISqlExpression start, ISqlExpression end)
		{
			var part = DatePartName(unit);

			if (part == null)
				return null;

			var intType  = Factory.GetDbDataType(typeof(int));
			var longType = Factory.GetDbDataType(typeof(long));

			if (unit != SqlIntervalUnit.Second)
			{
				return Factory.Cast(
					Factory.Function(intType, DateDiffFunction, Factory.Value(part), start, end),
					longType, true);
			}

			var days   = Factory.Function(intType, DateDiffFunction, Factory.Value("d"), start, end);
			var anchor = Factory.Function(Factory.GetDbDataType(start), DateAddFunction, Factory.Value("d"), days, start);

			var remainder  = Factory.Function(intType, DateDiffFunction, Factory.Value(part), anchor, end);
			var doubleType = Factory.GetDbDataType(typeof(double));

			return Factory.Add(doubleType,
				Factory.Multiply(doubleType, Factory.Function(doubleType, ToDoubleFunction, days), SecondsPerDay),
				remainder);
		}

		static readonly string[] AccessLikeCharactersToEscape = {"_", "?", "*", "%", "#", "-", "!"};

		public override bool LikeIsEscapeSupported => false;

		public override string[] LikeCharactersToEscape => AccessLikeCharactersToEscape;

		protected override bool SupportsNullIf => false;

		public override ISqlPredicate ConvertLikePredicate(SqlPredicate.Like predicate)
		{
			if (predicate.Escape != null)
			{
				return new SqlPredicate.Like(predicate.Expr1, predicate.IsNot, predicate.Expr2, null);
			}

			return base.ConvertLikePredicate(predicate);
		}

		protected override string EscapeLikePattern(string str)
		{
			var newStr = DataTools.EscapeUnterminatedBracket(str);
			if (string.Equals(newStr, str, StringComparison.Ordinal))
				newStr = newStr.Replace("[", "[[]", StringComparison.Ordinal);

			foreach (var s in LikeCharactersToEscape)
				newStr = newStr.Replace(s, "[" + s + "]", StringComparison.Ordinal);

			return newStr;
		}

		public override ISqlExpression EscapeLikeCharacters(ISqlExpression expression, ref ISqlExpression? escape)
		{
			// TODO: implement for ACE engine, as it has REPLACE
			throw new LinqToDBException("Access does not support `Replace` function which is required for such query.");
		}

		public override ISqlPredicate ConvertSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			var like   = ConvertSearchStringPredicateViaLike(predicate);
			var result = like;

			if (predicate.CaseSensitive.EvaluateBoolExpression(EvaluationContext) == true)
			{
				SqlPredicate.ExprExpr? subStrPredicate = null;

				switch (predicate.Kind)
				{
					case SqlPredicate.SearchString.SearchKind.StartsWith:
					{
						subStrPredicate =
							new SqlPredicate.ExprExpr(
								new SqlFunction(MappingSchema.GetDbDataType(typeof(int)),
									"InStr",
									new SqlValue(1),
									predicate.Expr1,
									predicate.Expr2,
									new SqlValue(0)),
								SqlPredicate.Operator.Equal,
								new SqlValue(1), null);

						break;
					}

					case SqlPredicate.SearchString.SearchKind.EndsWith:
					{
						var indexExpr = new SqlBinaryExpression(
							typeof(int),
							new SqlBinaryExpression(
								typeof(int),
								Factory.Length(predicate.Expr1),
								"-",
								Factory.Length(predicate.Expr2)
							),
							"+",
							new SqlValue(1));

						subStrPredicate =
							new SqlPredicate.ExprExpr(
								new SqlFunction(MappingSchema.GetDbDataType(typeof(int)),
									"InStr",
									indexExpr,
									predicate.Expr1,
									predicate.Expr2,
									new SqlValue(0)),
								SqlPredicate.Operator.Equal,
								indexExpr, null);

						break;
					}
					case SqlPredicate.SearchString.SearchKind.Contains:
					{
						subStrPredicate =
							new SqlPredicate.ExprExpr(
								new SqlFunction(MappingSchema.GetDbDataType(typeof(int)),
									"InStr",
									new SqlValue(1),
									predicate.Expr1,
									predicate.Expr2,
									new SqlValue(0)),
								SqlPredicate.Operator.GreaterOrEqual,
								new SqlValue(1), null);
						break;
					}

				}

				if (subStrPredicate != null)
				{
					result = new SqlSearchCondition(predicate.IsNot, canBeUnknown: null, like, subStrPredicate.MakeNot(predicate.IsNot));
				}
			}

			return result;
		}

		public override ISqlExpression ConvertCoalesce(SqlCoalesceExpression element)
		{
			if (element.SystemType == null)
				return element;

			// Strip NULL-literal operands before folding to IIF, matching base ConvertCoalesce —
			// otherwise a no-op guard like Coalesce(x, NULL) folds to IIF(x IS NULL, NULL, x)
			// (issue #5531).
			var reduced = RemoveNullValues(element);
			if (reduced is not SqlCoalesceExpression coalesce)
				return reduced;

			element = coalesce;

			if (element.Expressions.Length == 2)
			{
				return new SqlConditionExpression(new SqlPredicate.IsNull(element.Expressions[0], false), element.Expressions[1], element.Expressions[0]);
			}

			if (element.Expressions.Length > 2)
			{
				return new SqlConditionExpression(new SqlPredicate.IsNull(element.Expressions[0], false), new SqlCoalesceExpression(GetSubArray(element.Expressions)), element.Expressions[0]);
			}

			static ISqlExpression[] GetSubArray(ISqlExpression[] array)
			{
				var parms = new ISqlExpression[array.Length - 1];
				Array.Copy(array, 1, parms, 0, parms.Length);
				return parms;
			}

			return element;
		}

		// Access dates start at 0100-01-01, and it reads #0001-01-01# back as 2001.
		public override ISqlExpression ConvertDefaultValue(SqlDefaultValueExpression expression)
		{
			return RaiseDefaultDate(expression, new DateTime(100, 1, 1)) ?? base.ConvertDefaultValue(expression);
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			return func switch
			{
				{ Name: PseudoFunctions.TO_LOWER } => func.WithName("LCase"),
				{ Name: PseudoFunctions.TO_UPPER } => func.WithName("UCase"),
				{ Name: PseudoFunctions.LENGTH } => func.WithName("Len"),

				{
					Name: "CharIndex",
					Parameters: [var p0, var p1],
					Type: var type,
				} => new SqlFunction(type, "InStr", new SqlValue(1), p1, p0, new SqlValue(1)),

				{
					Name: "CharIndex",
					Parameters: [var p0, var p1, var p2],
					Type: var type,
				} => new SqlFunction(type, "InStr", p2, p1, p0, new SqlValue(1)),

				_ => base.ConvertSqlFunction(func),
			};
		}

		public override ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			if (element.Operation is SqlUnaryOperation.BitwiseNegation)
				return new SqlBinaryExpression(element.Type, new SqlValue(-1), "-", element.Expr, Precedence.Subtraction);

			return base.ConvertSqlUnaryExpression(element);
		}

		protected override ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			var expression = cast.Expression;
			var funcName   = string.Empty;

			switch (cast.SystemType.ToUnderlying().TypeCode)
			{
				case TypeCode.String   : funcName = "CStr";  break;
				case TypeCode.Boolean  : funcName = "CBool"; break;
				case TypeCode.DateTime :
					if (IsDateDataType(cast.ToType, "Date"))
						funcName = "DateValue";
					else if (IsTimeDataType(cast.ToType))
						funcName = "TimeValue";
					else
						funcName = "CDate";
					break;

				default:
					if (cast.SystemType == typeof(DateTime))
						goto case TypeCode.DateTime;

					return expression;
			}

			if (!string.IsNullOrEmpty(funcName))
			{
				var isNotNull = new SqlPredicate.IsNull(expression, true);
				var funcCall = new SqlFunction(cast.Type, funcName, parametersNullability: ParametersNullabilityType.NotNullable, canBeNull: false, expression);
				return new SqlConditionExpression(isNotNull, funcCall, new SqlValue(cast.Type, null));
			}

			return expression;
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			return element switch
			{
				SqlBinaryExpression(var type, var ex1, "%", var ex2) => new SqlBinaryExpression(type, ex1, "MOD", ex2, Precedence.Multiplicative),
				SqlBinaryExpression(var type, var ex1, "&", var ex2) => new SqlBinaryExpression(type, ex1, "BAND", ex2, Precedence.Bitwise),
				SqlBinaryExpression(var type, var ex1, "|", var ex2) => new SqlBinaryExpression(type, ex1, "BOR", ex2, Precedence.Bitwise - 1),
				// C# XOR only: a power reaches here as ^ too, at Precedence.Unary + 1 (MathMemberTranslator.Power).
				// BXOR binds looser than BOR in Access, so it sits below it.
				SqlBinaryExpression(var type, var ex1, "^", var ex2) { Precedence: Precedence.Bitwise } => new SqlBinaryExpression(type, ex1, "BXOR", ex2, Precedence.Bitwise - 2),
				SqlBinaryExpression(var type, var ex1, "/", var ex2) when IsDecimalLiteralBesideInteger(ex1, ex2) || IsDecimalLiteralBesideInteger(ex2, ex1)
					=> new SqlBinaryExpression(type, ToFloatingLiteral(ex1), "/", ToFloatingLiteral(ex2), element.Precedence),
				_ => base.ConvertSqlBinaryExpression(element),
			};
		}

		// Access types a numeric literal by its value: a whole one in the Long range is a Long, any other a Decimal of the
		// scale it is written with, and a division keeps the scale of a Decimal (10000000000000000 / 200000001 is 49999999,
		// 1.5 / 200000001 is 0.0). The cast that widens the integer beside such a floating literal is not written here, so
		// the literal itself is converted to the floating type it stands for. Beside any other operand it is left as it is: a
		// floating one makes the division floating, and the result of a decimal or currency one is read in that type.
		static bool IsDecimalLiteralBesideInteger(ISqlExpression literal, ISqlExpression other)
		{
			return IsDecimalLiteral(literal) && other.SystemType?.UnwrapNullableType() is { IsEnum: false, IsIntegerType: true };
		}

		static bool IsDecimalLiteral(ISqlExpression expression)
		{
			return expression switch
			{
				SqlValue { Value: double d } => !IsLongValue(d),
				SqlValue { Value: float f }  => !IsLongValue(f),
				_                            => false,
			};

			static bool IsLongValue(double value)
			{
				return value is >= int.MinValue and <= int.MaxValue && Math.Truncate(value) == value;
			}
		}

		ISqlExpression ToFloatingLiteral(ISqlExpression expression)
		{
			if (!IsDecimalLiteral(expression))
				return expression;

			var type = QueryHelper.GetDbDataType(expression, MappingSchema);

			return new SqlFunction(type, type.SystemType == typeof(float) ? "CSng" : "CDbl", parametersNullability: ParametersNullabilityType.NotNullable, canBeNull: false, expression);
		}

		bool _isDistinctOrderBy;

		// True is -1, so a boolean key sorts True first. A non-nullable key flips its direction instead of becoming an
		// expression DISTINCT would reject (Jet accepts it parenthesized); a nullable one is negated, keeping NULL first,
		// except under DISTINCT, where only the flip is accepted.
		// Either way the key leaves as an int, so the second convert pass of the remote path leaves it alone.
		protected internal override IQueryElement VisitSqlOrderByClause(SqlOrderByClause element)
		{
			var saved = _isDistinctOrderBy;

			_isDistinctOrderBy = element.SelectQuery?.Select.IsDistinct == true;

			var result = base.VisitSqlOrderByClause(element);

			_isDistinctOrderBy = saved;

			return result;
		}

		protected internal override IQueryElement VisitSqlOrderByItem(SqlOrderByItem element)
		{
			var isDistinct = _isDistinctOrderBy;
			var newElement = (SqlOrderByItem)base.VisitSqlOrderByItem(element);

			if (newElement.IsPositioned || !IsBooleanSortKey(newElement.Expression))
				return newElement;

			var flip = (isDistinct && !CanNegateSortKeyUnderDistinct) || !newElement.Expression.CanBeNullable(NullabilityContext);

			return new SqlOrderByItem(ToSortKey(newElement.Expression, flip), newElement.IsDescending != flip, false, newElement.NullsPosition);
		}

		/// <summary>
		/// Whether the engine accepts a negated boolean sort key under <c>DISTINCT</c>, so a nullable key keeps NULL first
		/// there too. Jet and ACE reject it as conflicting with <c>DISTINCT</c>.
		/// </summary>
		protected virtual bool CanNegateSortKeyUnderDistinct => false;

		protected internal override IQueryElement VisitSqlWindowOrderItem(SqlWindowOrderItem element)
		{
			var newElement = (SqlWindowOrderItem)base.VisitSqlWindowOrderItem(element);

			if (!IsBooleanSortKey(newElement.Expression))
				return newElement;

			var flip = !newElement.Expression.CanBeNullable(NullabilityContext);

			return new SqlWindowOrderItem(ToSortKey(newElement.Expression, flip), newElement.IsDescending != flip, newElement.NullsPosition);
		}

		// Only a Yes/No value stores True as -1; a converted or differently typed column already sorts in CLR order.
		bool IsBooleanSortKey(ISqlExpression expr)
		{
			return (expr.SystemType == typeof(bool) || expr.SystemType == typeof(bool?))
				&& QueryHelper.UnwrapNullablity(expr) is not (SqlValue or SqlParameter)
				&& QueryHelper.GetColumnDescriptor(expr)?.ValueConverter == null
				&& QueryHelper.GetDbDataType(expr, MappingSchema).DataType is DataType.Boolean or DataType.Undefined;
		}

		ISqlExpression ToSortKey(ISqlExpression expr, bool flip)
		{
			return flip
				? new SqlExpression(Factory.GetDbDataType(typeof(int)), "({0})", Precedence.Unknown, expr)
				: Factory.Negate(Factory.GetDbDataType(typeof(int?)), expr);
		}
	}
}
