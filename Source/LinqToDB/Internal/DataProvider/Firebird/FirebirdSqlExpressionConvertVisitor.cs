using System;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	public class FirebirdSqlExpressionConvertVisitor : SqlExpressionConvertVisitor
	{
		public FirebirdSqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		protected override bool ConcatRequiresExplicitStringCast => false;

		/// <inheritdoc />
		public override bool CanLowerIntervalDifference => true;

		/// <summary>
		/// Elapsed ticks from <c>DATEDIFF</c> at millisecond resolution, which Firebird answers with one decimal
		/// place.
		/// </summary>
		/// <remarks>
		/// That tenth of a millisecond is exactly what a Firebird timestamp stores - its resolution is a hundred
		/// microseconds - so scaling the count to ticks loses nothing, and the scaled value is always whole.
		/// <para>
		/// Every version comes through here, including 2.5 - this class is what <c>FirebirdSqlOptimizer</c> builds,
		/// and the later ones derive from it - so the count is taken at whatever fidelity the version offers rather
		/// than being asked for by version. From 3 on the answer carries that tenth and is exact against what the
		/// timestamp stores. On 2.5 it is truncated to a whole millisecond, which is what
		/// <see cref="IntervalResolution"/> below declares.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			var longType     = Factory.GetDbDataType(typeof(long));
			var tenthsType   = Factory.GetDbDataType(typeof(decimal)).WithPrecisionScale(18, 1);
			var milliseconds = Factory.Function(tenthsType, "DateDiff", Factory.Fragment("millisecond"), element.Start, element.End);

			// Taken to a whole number of tenths before it is widened to ticks. Scaled while it is still a decimal, the
			// count is held with its decimal place as a 64-bit integer, and before 4 that overflows past about 2,900
			// years. The product is cast back as well: from 4 on a BIGINT product is an INT128.
			var tenths = Factory.Cast(Factory.Multiply(tenthsType, milliseconds, 10), longType, true);

			return Factory.Cast(Factory.Multiply(longType, tenths, TimeSpan.TicksPerMillisecond / 10), longType, true);
		}

		/// <inheritdoc />
		/// <remarks>
		/// Lowered below without going through <c>FinestDateUnit</c>: <c>DATEADD</c> takes a millisecond amount
		/// directly.
		/// </remarks>
		public override bool CanLowerIntervalShift => true;

		/// <summary>
		/// Shifts through <c>DATEADD(day, days, date)</c>, then <c>DATEADD(millisecond, rest, ...)</c> by what is left
		/// of the last day.
		/// </summary>
		/// <remarks>
		/// Split at the day because 2.5 takes a 32-bit amount, which a millisecond count passes after 25 days; a day
		/// count and the milliseconds of one day both fit it on every version.
		/// <para>
		/// From 3 on the remainder keeps a tenth of a millisecond, what a <c>TIMESTAMP</c> stores, as a
		/// <c>decimal(18,1)</c> - the type <see cref="ElapsedTicks"/> counts in - since an integer division would drop
		/// the fraction. 2.5 measures whole milliseconds only (<see cref="IntervalResolution"/>), and its remainder is
		/// divided as an integer.
		/// </para>
		/// <para>
		/// A <see cref="DateTime"/> is cast to <c>TIMESTAMP</c> first, whatever its mapping declares: a <c>DATE</c>
		/// has no time of day, and shifting it by milliseconds keeps none, while a <c>DATE</c> column mapped as a
		/// plain <see cref="DateTime"/> is not declared as one. The target is built from the CLR type, so a mapped
		/// <c>DbType</c> does not render the cast as the type it was meant to leave; over a <c>TIMESTAMP</c> the
		/// cast changes nothing.
		/// </para>
		/// </remarks>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			var longType   = Factory.GetDbDataType(typeof(long));
			var tenthsType = Factory.GetDbDataType(typeof(decimal)).WithPrecisionScale(18, 1);

			var ticks        = element.IsSubtract ? Factory.Multiply(longType, element.Interval, -1L) : element.Interval;
			var days         = TruncateDivide(ticks, TimeSpan.TicksPerDay);
			var rest         = TruncateRemainder(ticks, TimeSpan.TicksPerDay);
			var milliseconds = IntervalResolution == SqlIntervalUnit.Millisecond
				? Factory.Div(longType, rest, TimeSpan.TicksPerMillisecond)
				: Factory.Div(tenthsType,
					Factory.Cast(Factory.Div(longType, rest, TimeSpan.TicksPerMillisecond / 10), tenthsType, true),
					10);

			var temporal     = element.Temporal;
			var temporalType = Factory.GetDbDataType(temporal);

			if (temporalType.SystemType.ToUnderlying() == typeof(DateTime))
			{
				temporalType = new DbDataType(temporalType.SystemType, DataType.DateTime);
				temporal     = Factory.Cast(temporal, temporalType, true);
			}

			var shifted = Factory.Function(temporalType, "DateAdd", Factory.Fragment("day"), days, temporal);

			return Factory.Function(temporalType, "DateAdd", Factory.Fragment("millisecond"), milliseconds, shifted);
		}

		/// <summary>
		/// 2.5 truncates the count to a whole millisecond, so a component asked for below one is identically zero
		/// rather than merely imprecise, and is declined here instead. Overridden back to
		/// <see cref="SqlIntervalUnit.Tick"/> on <see cref="Firebird3SqlExpressionConvertVisitor"/>, which is what
		/// the provider builds from version 3 up.
		/// </summary>
		/// <remarks>
		/// Measured rather than taken from the release notes: against engine 2.5.9 and 3.0.10, a gap of 0.4 ms
		/// answers <c>0</c> and <c>0.4</c> respectively, and 1.5 ms answers <c>1</c> and <c>1.5</c>. The hundred
		/// microseconds a <c>TIMESTAMP</c> stores has been so since 2.5 - what arrived later is the fractional
		/// <c>DATEDIFF</c>, and it arrived in 3.
		/// </remarks>
		public override SqlIntervalUnit IntervalResolution => SqlIntervalUnit.Millisecond;

		#region LIKE

		protected static string[] LikeFirebirdEscapeSymbols = { "_", "%" };

		public override string[] LikeCharactersToEscape    => LikeFirebirdEscapeSymbols;
		public override bool     LikeValueParameterSupport => false;

		#endregion

		public override ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			if (element.Operation is SqlUnaryOperation.BitwiseNegation)
				return new SqlFunction(element.Type, "BIN_NOT", element.Expr);

			return base.ConvertSqlUnaryExpression(element);
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			return element.Operation switch
			{
				"%"                                           => new SqlFunction(element.Type, "Mod", element.Expr1, element.Expr2),
				"&"                                           => new SqlFunction(element.Type, "Bin_And", element.Expr1, element.Expr2),
				"|"                                           => new SqlFunction(element.Type, "Bin_Or", element.Expr1, element.Expr2),
				"^"                                           => new SqlFunction(element.Type, "Bin_Xor", element.Expr1, element.Expr2),
				"/" when IsFractionalLiteralBesideInteger(element.Expr1, element.Expr2) || IsFractionalLiteralBesideInteger(element.Expr2, element.Expr1)
					=> new SqlBinaryExpression(element.Type, ToFloatingLiteral(element.Expr1), "/", ToFloatingLiteral(element.Expr2), element.Precedence),
				_                                             => base.ConvertSqlBinaryExpression(element),
			};
		}

		// Firebird types a fractional literal written without an exponent as an exact NUMERIC of the scale it is written
		// with, and a division of exact numbers has the sum of their scales (0.5 / 3 is 0.1). Beside an integer, which the
		// query builder does not widen beside a fractional operand, such a floating literal is cast to the floating type it
		// stands for. Beside any other operand it is left as it is: a floating one makes the division floating, and a
		// decimal one gives it the scale of a decimal.
		static bool IsFractionalLiteralBesideInteger(ISqlExpression literal, ISqlExpression other)
		{
			return IsFractionalLiteral(literal) && other.SystemType?.UnwrapNullableType() is { IsEnum: false, IsIntegerType: true };
		}

		static bool IsFractionalLiteral(ISqlExpression expression)
		{
			return expression switch
			{
				SqlValue { Value: double d } => IsFractional(d),
				SqlValue { Value: float f }  => IsFractional(f),
				_                            => false,
			};

			// NaN is written as an expression, and an infinity is whole
			static bool IsFractional(double value)
			{
				return !double.IsNaN(value) && Math.Truncate(value) != value;
			}
		}

		ISqlExpression ToFloatingLiteral(ISqlExpression expression)
		{
			if (!IsFractionalLiteral(expression))
				return expression;

			return Factory.Cast(expression, QueryHelper.GetDbDataType(expression, MappingSchema), true);
		}

		protected virtual bool? GetCaseSensitiveParameter(SqlPredicate.SearchString predicate)
		{
			var caseSensitive = predicate.CaseSensitive.EvaluateExpression(EvaluationContext);

			return caseSensitive switch
			{
				'0' => false,
				'1' => true,
				bool boolValue => boolValue,
				_ => null,
			};
		}

		public override ISqlPredicate ConvertSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			var caseSensitive = GetCaseSensitiveParameter(predicate);

			// for explicit case-sensitive search we apply "CAST({0} AS BLOB)" to searched string as COLLATE's collation is character set-dependent
			switch (predicate.Kind)
			{
				case SqlPredicate.SearchString.SearchKind.EndsWith:
				{
					if (caseSensitive == false)
					{
						predicate = new SqlPredicate.SearchString(
							PseudoFunctions.MakeToLower(predicate.Expr1, MappingSchema),
							predicate.IsNot,
							PseudoFunctions.MakeToLower(predicate.Expr2, MappingSchema), predicate.Kind,
							predicate.CaseSensitive);
					}
					else if (caseSensitive == true)
					{
						predicate = new SqlPredicate.SearchString(
							new SqlExpression(MappingSchema.GetDbDataType(typeof(string)), "CAST({0} AS BLOB)", Precedence.Primary, predicate.Expr1),
							predicate.IsNot,
							predicate.Expr2,
							predicate.Kind,
							predicate.CaseSensitive);
					}

					return ConvertSearchStringPredicateViaLike(predicate);
				}

				case SqlPredicate.SearchString.SearchKind.StartsWith:
				{
					var expr = new SqlExpression(MappingSchema.GetDbDataType(typeof(bool)),
						predicate.IsNot ? "{0} NOT STARTING WITH {1}" : "{0} STARTING WITH {1}",
						Precedence.Comparison,
						SqlFlags.IsPredicate,
						ParametersNullabilityType.IfAnyParameterNullable,
						TryConvertToValue(
							caseSensitive switch
							{
								false => PseudoFunctions.MakeToLower(predicate.Expr1, MappingSchema),
								true  => new SqlExpression(MappingSchema.GetDbDataType(typeof(string)), "CAST({0} AS BLOB)", Precedence.Primary, predicate.Expr1),
								_     => predicate.Expr1,
							},
							EvaluationContext
						),
						TryConvertToValue(
							caseSensitive == false
								? PseudoFunctions.MakeToLower(predicate.Expr2, MappingSchema)
								: predicate.Expr2, EvaluationContext
						)
					) { CanBeNull = false };

					return new SqlSearchCondition(false, canBeUnknown: null, new SqlPredicate.Expr(expr));
				}

				case SqlPredicate.SearchString.SearchKind.Contains:
				{
					if (caseSensitive == false)
					{
						var expr = new SqlExpression(MappingSchema.GetDbDataType(typeof(bool)),
							predicate.IsNot ? "{0} NOT CONTAINING {1}" : "{0} CONTAINING {1}",
							precedence : Precedence.Comparison,
							flags : SqlFlags.IsPredicate,
							nullabilityType : ParametersNullabilityType.IfAnyParameterNullable,
							TryConvertToValue(predicate.Expr1, EvaluationContext),
							TryConvertToValue(predicate.Expr2, EvaluationContext)) { CanBeNull = false };

						return new SqlSearchCondition(false, canBeUnknown: null, new SqlPredicate.Expr(expr));
					}
					else
					{
						if (caseSensitive == true)
						{
							predicate = new SqlPredicate.SearchString(
								new SqlExpression(MappingSchema.GetDbDataType(typeof(string)), "CAST({0} AS BLOB)", Precedence.Primary, predicate.Expr1),
								predicate.IsNot,
								predicate.Expr2,
								predicate.Kind,
								new SqlValue(false));
						}

						return ConvertSearchStringPredicateViaLike(predicate);
					}
				}

				default:
					throw new InvalidOperationException($"Unexpected predicate: {predicate.Kind}");
			}
		}

		protected override ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			if (cast.SystemType.ToUnderlying() == typeof(bool))
			{
				if (cast.Type.DataType == DataType.Boolean && cast.Expression is not ISqlPredicate)
				{
					if (cast.Expression is SqlValue)
						return cast.Expression;

					var sc = new SqlSearchCondition()
						.AddNotEqual(cast.Expression, new SqlValue(QueryHelper.GetDbDataType(cast.Expression, MappingSchema), 0), DataOptions.LinqOptions.CompareNulls);
					return sc;
				}
			}
			else if (cast.SystemType.ToUnderlying() == typeof(string) && cast.Expression.SystemType?.ToUnderlying() == typeof(Guid))
			{
				return Translation.FirebirdMemberTranslator.TranslateGuidToString(cast.Expression, Factory);
			}
			else if (cast.SystemType.ToUnderlying() == typeof(Guid) && cast.Expression.SystemType?.ToUnderlying() == typeof(string))
			{
				return new SqlFunction(cast.Type, "CHAR_TO_UUID", cast.Expression);
			}
			else if (cast.ToType.DataType == DataType.Decimal)
			{
				if (cast.ToType.Precision == null && cast.ToType.Scale == null)
				{
					//TODO: check default precision and scale
					cast = cast.WithToType(cast.ToType.WithPrecisionScale(18, 10));
				}
			}

			cast = FloorBeforeConvert(cast);

			return base.ConvertConversion(cast);
		}

		protected internal override IQueryElement VisitExprPredicate(SqlPredicate.Expr predicate)
		{
			return predicate switch
			{
				{ ElementType: QueryElementType.ExprPredicate, Expr1: SqlParameter { Type.DataType: not DataType.Boolean } p } =>
					Visit(
						new SqlPredicate.ExprExpr(
							p,
							SqlPredicate.Operator.Equal,
							MappingSchema.GetSqlValue(p.Type, true),
							DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? true : null
						)
					),

				_ => base.VisitExprPredicate(predicate),
			};
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			return func switch
			{
				{ Name: PseudoFunctions.LENGTH } => func.WithName("CHAR_LENGTH"),
				_                                => base.ConvertSqlFunction(func),
			};
		}

		protected override ISqlExpression WrapColumnExpression(ISqlExpression expr)
		{
			if (expr is SqlValue
				{
					Value: uint or long or ulong or float or double or decimal,
				} value)
			{
				expr = new SqlCastExpression(expr, value.ValueType, null, isMandatory: true);
			}

			if (expr is SqlParameter { IsQueryParameter: false } param)
			{
				var paramType = param.Type.SystemType.UnwrapNullableType();
				if (paramType == typeof(uint)
					|| paramType == typeof(long)
					|| paramType == typeof(ulong)
					|| paramType == typeof(float)
					|| paramType == typeof(double)
					|| paramType == typeof(decimal))
					expr = new SqlCastExpression(expr, param.Type, null, isMandatory: true);
			}

			return base.WrapColumnExpression(expr);
		}
	}
}
