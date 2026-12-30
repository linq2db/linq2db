using System;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Informix
{
	public class InformixSqlExpressionConvertVisitor : SqlExpressionConvertVisitor
	{
		public InformixSqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		protected override bool SupportsNullInColumn              => false;
		protected override bool SupportsDistinctAsExistsIntersect => true;
		protected override bool ConcatRequiresExplicitStringCast  => false;
		// IFX expression cannot be predicate
		protected override bool ForceConvertSetValue              => true;

		public override ISqlPredicate ConvertLikePredicate(SqlPredicate.Like predicate)
		{
			//Informix cannot process parameter in Like template (only Informix provider, not InformixDB2)
			//
			// The literal stands in for the parameter, so it takes the value the parameter would send - after the
			// column's value converter - not the client value.
			if (EvaluationContext.ParameterValues != null
				&& predicate.Expr2.ElementType != QueryElementType.SqlValue
				&& predicate.Expr2.TryEvaluateExpressionForServer(EvaluationContext, out var value))
			{
				var exp2 = new SqlValue(QueryHelper.GetDbDataType(predicate.Expr2, MappingSchema), value);

				predicate = new SqlPredicate.Like(predicate.Expr1, predicate.IsNot, exp2, predicate.Escape);
			}

			return predicate;
		}

		public override ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			if (element.Operation is SqlUnaryOperation.BitwiseNegation)
				return new SqlFunction(element.Type, "BITNOT", element.Expr);

			return base.ConvertSqlUnaryExpression(element);
		}

		public override IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			return element.Operation switch
			{
				"%"                                           => new SqlFunction(element.Type, "Mod", element.Expr1, element.Expr2),
				"&"                                           => new SqlFunction(element.Type, "BitAnd", element.Expr1, element.Expr2),
				"|"                                           => new SqlFunction(element.Type, "BitOr", element.Expr1, element.Expr2),
				"^"                                           => new SqlFunction(element.Type, "BitXor", element.Expr1, element.Expr2),
				_                                             => base.ConvertSqlBinaryExpression(element),
			};
		}

		/// <inheritdoc />
		/// <remarks>Lowered below without going through <c>FinestDateUnit</c>, which the default reads.</remarks>
		public override bool CanLowerIntervalShift => true;

		/// <summary>
		/// Shifts by a native interval, counted in the hundred-thousandths of a second a <c>DATETIME</c> keeps.
		/// </summary>
		/// <remarks>
		/// The date is cast to <c>DATETIME YEAR TO FRACTION(5)</c> first: one that ends before <c>FRACTION(5)</c>
		/// refuses the interval ("Intervals or datetimes are incompatible"), and what the column was created as is
		/// not known here.
		/// </remarks>
		protected override ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			var longType     = Factory.GetDbDataType(typeof(long));
			var intervalType = Factory.GetDbDataType(typeof(TimeSpan));

			// The / of two integers is a decimal here.
			var units    = Factory.Function(longType, "Trunc", Factory.Div(longType, element.Interval, Factory.Value(longType, TimeSpan.TicksPerMillisecond / 100)));
			var interval = Factory.Multiply(intervalType, Factory.NotNullExpression(intervalType, "INTERVAL(0 00:00:00.00001) DAY(9) TO FRACTION(5)"), units);

			var temporal = AsFineDateTime(element.Temporal, element.Type.SystemType);
			var type     = Factory.GetDbDataType(temporal);

			return element.IsSubtract
				? Factory.Sub(type, temporal, interval)
				: Factory.Add(type, temporal, interval);
		}

		/// <param name="temporal">The date that is shifted.</param>
		/// <param name="shiftedType">The type of the shift, which is what a converter stores.</param>
		ISqlExpression AsFineDateTime(ISqlExpression temporal, Type shiftedType)
		{
			var type = Factory.GetDbDataType(temporal).WithSystemType(shiftedType);

			if (type.SystemType.ToUnderlying() != typeof(DateTime) || temporal is SqlCastExpression { ToType: { DataType: DataType.DateTime2, Precision: 5 } })
				return temporal;

			return Factory.Cast(temporal, new DbDataType(type.SystemType, DataType.DateTime2, null, null, 5, null), true);
		}

		protected override SqlCoalesceExpression? WrapBooleanCoalesceItems(SqlCoalesceExpression element, IQueryElement newElement, bool forceConvert = false)
		{
			return base.WrapBooleanCoalesceItems(element, newElement, forceConvert: true);
		}

		public override ISqlExpression ConvertCoalesce(SqlCoalesceExpression element)
		{
			if (element.SystemType == null)
				return element;

			// Strip NULL-literal operands before folding to Nvl, matching base ConvertCoalesce —
			// otherwise a no-op guard like Coalesce(x, NULL) folds to Nvl(x, NULL) (issue #5531).
			var reduced = RemoveNullValues(element);
			if (reduced is not SqlCoalesceExpression coalesce)
				return reduced;

			return ConvertCoalesceToBinaryFunc(coalesce, "Nvl", supportsParameters: false);
		}

		//TODO: Move everything to SQLBuilder
		protected override ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			var toType       = cast.ToType;
			var argument     = cast.Expression;
			var argumentType = QueryHelper.GetDbDataType(argument, MappingSchema);

			var isNull = argument is SqlValue sqlValue && sqlValue.Value == null;

			if (!isNull)
			{
				switch (Type.GetTypeCode(cast.SystemType.ToUnderlying()))
				{
					case TypeCode.String   :
					{
						var stype = argument.SystemType!.ToUnderlying();
						if (stype == typeof(DateTime))
						{
							return new SqlFunction(cast.Type, "To_Char", argument, new SqlValue("%Y-%m-%d %H:%M:%S.%F"));
						}
#if SUPPORTS_DATEONLY
						if (stype == typeof(DateOnly))
						{
							return new SqlFunction(cast.Type, "To_Char", argument, new SqlValue("%Y-%m-%d"));
						}
#endif
						if (stype.IsNumberType)
						{
							return new SqlFunction(cast.Type, "To_Char", argument);
						}

						break;
					}

					case TypeCode.UInt64   :
						if (argument.SystemType!.IsFloatType)
							argument = new SqlFunction(cast.Type, "Floor", argument);
						break;

					case TypeCode.DateTime :
						if (argument.ElementType == QueryElementType.SqlParameter && argumentType.Equals(toType))
							break;

						// DataType.Date is DATETIME YEAR TO DAY here, as in DDL and in .Date: Date() would make a DATE, which a
						// UNION or CASE refuses beside one
						if (IsDateDataType(toType, "Date"))
						{
							var date = argument.SystemType == typeof(string)
								? new SqlFunction(cast.Type, "To_Date", argument, new SqlValue("%Y-%m-%d"))
								: argument;

							return new SqlFunction(cast.Type, "Extend", ParametersNullabilityType.SameAsFirstParameter, date, new SqlFragment("Year to Day"));
						}

						if ((IsDateTime2Type(cast.ToType, "DateTime2")
								|| IsDateTimeType(cast.ToType, "DateTime")
								|| IsSmallDateTimeType(cast.ToType, "SmallDateTime"))
							&& argument.SystemType == typeof(string))
						{
							return new SqlFunction(cast.Type, "To_Date", argument, new SqlValue("%Y-%m-%d %H:%M:%S"));
						}

						if (IsTimeDataType(cast.ToType))
						{
							return new SqlCastExpression(new SqlExpression(QueryHelper.GetDbDataType(cast.Expression, MappingSchema), "Extend({0}, Hour to Second)", Precedence.Primary, argument), new DbDataType(typeof(string), DataType.Char, null, 8), null, true);
						}

						// To_Date over a value that already is a date/time cannot pick an overload
						if (argument.SystemType?.ToUnderlying() is var argSystemType && (argSystemType == typeof(DateTime) || argSystemType == typeof(DateTimeOffset)))
							break;

						return new SqlFunction(cast.Type, "To_Date", argument);

					case TypeCode.Boolean:
						// boolean literal already has explicit cast
						if (argument is SqlValue { Value: bool, ValueType.DataType: DataType.Boolean })
							return argument;
						break;

					default:
						if (cast.SystemType.ToUnderlying() == typeof(DateTimeOffset))
							goto case TypeCode.DateTime;
						break;
				}
			}

			return base.ConvertConversion(cast);
		}

		// IFX rejects a temporal parameter, cast or not, next to a non-parameter value in CASE results
		static bool IsTemporalParameter(ISqlExpression? result, out bool isOtherValue)
		{
			isOtherValue = false;

			if (result == null)
				return false;

			var expr = QueryHelper.UnwrapNullablity(result);

			if (expr is SqlValue { Value: null })
				return false;

			var parameter = expr switch
			{
				SqlParameter               p                              => p,
				SqlParameterCastExpression { Parameter : var p }          => p,
				SqlCastExpression          { Expression: SqlParameter p } => p,
				_                                                         => null,
			};

			if (parameter is { IsQueryParameter: true } && IsTemporal(parameter.Type.SystemType))
				return true;

			isOtherValue = true;
			return false;

			static bool IsTemporal(Type? type)
			{
				type = type?.ToUnderlying();

				if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
					return true;

#if SUPPORTS_DATEONLY
				if (type == typeof(DateOnly))
					return true;
#endif

				return false;
			}
		}

		// the parameter is shared by every usage, so inline a copy at this position only
		static ISqlExpression InlineTemporalParameter(ISqlExpression result)
		{
			return IsTemporalParameter(result, out _) ? QueryHelper.MarkAsNonQueryParameters(result) : result;
		}

		protected override ISqlExpression ConvertSqlCaseExpression(SqlCaseExpression element)
		{
			var hasTemporalParameter = IsTemporalParameter(element.ElseExpression, out var hasOtherValue);

			for (var i = 0; i < element.Cases.Count; i++)
			{
				hasTemporalParameter |= IsTemporalParameter(element.Cases[i].ResultExpression, out var isOtherValue);
				hasOtherValue        |= isOtherValue;
			}

			if (hasTemporalParameter && hasOtherValue)
			{
				var cases = new SqlCaseExpression.CaseItem[element.Cases.Count];

				for (var i = 0; i < cases.Length; i++)
					cases[i] = new SqlCaseExpression.CaseItem(element.Cases[i].Condition, InlineTemporalParameter(element.Cases[i].ResultExpression));

				element = new SqlCaseExpression(
					element.Type,
					cases,
					element.ElseExpression == null ? null : InlineTemporalParameter(element.ElseExpression));
			}

			if (element.ElseExpression != null)
			{
				var elseExpression = FoldValuePredicate(element.ElseExpression, includeFields : true, forceConvert: true);

				if (!ReferenceEquals(elseExpression, element.ElseExpression))
				{
					return new SqlCaseExpression(element.Type, element.Cases, elseExpression);
				}
			}

			return element;
		}

		protected override SqlCaseExpression.CaseItem ConvertCaseItem(SqlCaseExpression.CaseItem newElement)
		{
			var resultExpr = FoldValuePredicate(newElement.ResultExpression, includeFields : true, forceConvert: true);

			if (!ReferenceEquals(resultExpr, newElement.ResultExpression))
			{
				newElement = new SqlCaseExpression.CaseItem(newElement.Condition, resultExpr);
			}

			return newElement;
		}

		protected override ISqlExpression ConvertSqlCondition(SqlConditionExpression element)
		{
			var isTrueParameter  = IsTemporalParameter(element.TrueValue,  out var trueIsOtherValue);
			var isFalseParameter = IsTemporalParameter(element.FalseValue, out var falseIsOtherValue);

			var trueValue  = isTrueParameter  && falseIsOtherValue ? QueryHelper.MarkAsNonQueryParameters(element.TrueValue)  : element.TrueValue;
			var falseValue = isFalseParameter && trueIsOtherValue  ? QueryHelper.MarkAsNonQueryParameters(element.FalseValue) : element.FalseValue;

			trueValue  = FoldValuePredicate(trueValue,  includeFields : false, forceConvert: true);
			falseValue = FoldValuePredicate(falseValue, includeFields : false, forceConvert: true);

			if (!ReferenceEquals(trueValue, element.TrueValue) || !ReferenceEquals(falseValue, element.FalseValue))
			{
				return new SqlConditionExpression(element.Condition, trueValue, falseValue);
			}

			return element;
		}

		protected internal override IQueryElement VisitInListPredicate(SqlPredicate.InList predicate)
		{
			var element = base.VisitInListPredicate(predicate);

			if (element is SqlPredicate.InList { Expr1: SqlValue { Value: null } value } p)
			{
				// IFX doesn't support
				// NULL [NOT] IN (...)
				// but support typed NULL or parameter
				// for non-query parameter same code exists in SqlBuilder
				var nullCast = new SqlCastExpression(value, value.ValueType, null, isMandatory: true);
				element      = new SqlPredicate.InList(nullCast, p.WithNull, p.IsNot, p.Values);
			}

			return element;
		}

		protected internal override IQueryElement VisitInSubQueryPredicate(SqlPredicate.InSubQuery predicate)
		{
			var element = base.VisitInSubQueryPredicate(predicate);

			if (element is SqlPredicate.InSubQuery { Expr1: SqlValue { Value: null } value } p)
			{
				// IFX doesn't support
				// NULL [NOT] IN (...)
				// but support typed NULL or parameter
				// for non-query parameter same code exists in SqlBuilder
				var nullCast = new SqlCastExpression(value, value.ValueType, null, isMandatory: true);
				element      = new SqlPredicate.InSubQuery(nullCast, p.IsNot, p.SubQuery, p.DoNotConvert);
			}

			return element;
		}

		protected override ISqlExpression WrapColumnExpression(ISqlExpression expr)
		{
			var columnExpression = base.WrapColumnExpression(expr);

			if (columnExpression.SystemType == typeof(bool))
			{
				var unwrapped = QueryHelper.UnwrapNullablity(columnExpression);

				if (unwrapped is not SqlFunction and not SqlValue and not SqlCastExpression
					&& !QueryHelper.IsBoolean(columnExpression, includeFields: true))
				{
					columnExpression = new SqlCastExpression(columnExpression, new DbDataType(columnExpression.SystemType!, DataType.Boolean), null, isMandatory: true);
				}
			}

			return columnExpression;
		}

		protected override IQueryElement ConvertIsDistinctPredicateAsIntersect(SqlPredicate.IsDistinct predicate)
		{
			// The INTERSECT emulation is a new tree, but its leaf expressions still belong to the statement
			// this visitor was handed, which on a Transform pass is the cached one. The wrap therefore runs
			// in the traversal's own mode rather than the Modify default the FinalizeStatement callers use,
			// so that a cast copy is rebuilt into a new parent instead of written into a shared one.
			return InformixSqlOptimizer.WrapParameters(
				base.ConvertIsDistinctPredicateAsIntersect(predicate),
				VisitMode);
		}

		protected internal override IQueryElement VisitExprPredicate(SqlPredicate.Expr predicate)
		{
			var newElement = base.VisitExprPredicate(predicate);

			if (newElement is SqlPredicate.Expr { Expr1: SqlParameter { IsQueryParameter: true, Type.DataType: DataType.Boolean } p })
			{
				// The cast marks this usage only - the parameter instance is shared by every reference to it,
				// and on a Transform pass belongs to the cached statement. `p` is reached by navigating into
				// the predicate, so the predicate's own visit mode says nothing about who owns it.
				return new SqlPredicate.Expr(QueryHelper.EnsureParameterCast(p));
			}

			return newElement;
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			switch (func.Name)
			{
				case PseudoFunctions.LENGTH:
				{
					/*
					 * CHAR_LENGTH(value + ".") - 1
					 */

					var value     = func.Parameters[0];
					var valueType = Factory.GetDbDataType(value);
					var funcType  = Factory.GetDbDataType(typeof(int));

					var valueString = Factory.Concat(value, Factory.Value(valueType, "."));
					var valueLength = Factory.Function(funcType, "CHAR_LENGTH", valueString);

					return Factory.Sub(func.Type, valueLength, Factory.Value(func.Type, 1));
}
			}

			return base.ConvertSqlFunction(func);
		}

		/// <summary>
		/// <c>The ntile, lead, lag and ranking window functions require window order</c>, and a frame separately
		/// reports <c>The window frame extent specification requires window order clause</c>. <c>ROW_NUMBER</c> and
		/// the <c>*_VALUE</c> pair are not counted as ranking functions here, and an unframed aggregate is free.
		/// </summary>
		protected override bool IsWindowOrderByRequired(SqlExtendedFunction func)
			=> func.FrameClause != null
				|| IsOrderDependentWindowFunction(func.FunctionName)
				|| func.FunctionName is "NTILE";
	}
}
