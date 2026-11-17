using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;

using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Remote;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Translation
{
	public static class SqlExpressionFactoryExtensions
	{
		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Fragment(this ISqlExpressionFactory factory, [SqlText(SqlTextKind.Fragment)] string fragmentText, params ISqlExpression[] parameters)
		{
			return new SqlFragment(fragmentText, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Fragment(this ISqlExpressionFactory factory, [SqlText(SqlTextKind.Fragment)] string fragmentText, int precedence, params ISqlExpression[] parameters)
		{
			return new SqlFragment(fragmentText, precedence, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Expression(this ISqlExpressionFactory factory, DbDataType dataType, [SqlText(SqlTextKind.Expression)] string expr, params ISqlExpression[] parameters)
		{
			return factory.Expression(dataType, Precedence.Primary, expr, null, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Expression(this ISqlExpressionFactory factory, DbDataType dataType, [SqlText(SqlTextKind.Expression)] string expr, int precedence, params ISqlExpression[] parameters)
		{
			return factory.Expression(dataType, precedence, expr, null, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression NotNullExpression(this ISqlExpressionFactory factory, DbDataType dataType, [SqlText(SqlTextKind.Expression)] string expr, params ISqlExpression[] parameters)
		{
			return factory.NotNullExpression(dataType, Precedence.Primary, expr, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression NonPureExpression(this ISqlExpressionFactory factory, DbDataType dataType, [SqlText(SqlTextKind.Expression)] string expr, params ISqlExpression[] parameters)
		{
			return new SqlExpression(dataType, expr, Precedence.Primary, SqlFlags.None, ParametersNullabilityType.IfAnyParameterNullable, null, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Expression(this ISqlExpressionFactory factory, DbDataType dataType, int precedence, [SqlText(SqlTextKind.Expression)] string expr, params ISqlExpression[] parameters)
		{
			return new SqlExpression(dataType, expr, precedence, SqlFlags.None, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Expression(this ISqlExpressionFactory factory, DbDataType dataType, int precedence, [SqlText(SqlTextKind.Expression)] string expr, bool? canBeNull, params ISqlExpression[] parameters)
		{
			return new SqlExpression(dataType, expr, precedence, SqlFlags.None, canBeNull, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression NotNullExpression(this ISqlExpressionFactory factory, DbDataType dataType, int precedence, [SqlText(SqlTextKind.Expression)] string expr, params ISqlExpression[] parameters)
		{
			return new SqlExpression(dataType, expr, precedence, SqlFlags.None, ParametersNullabilityType.NotNullable, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Function(this ISqlExpressionFactory factory, DbDataType type, [SqlText(SqlTextKind.Function)] string functionName, params ISqlExpression[] parameters)
		{
			return new SqlFunction(type, functionName, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Function(this ISqlExpressionFactory factory, DbDataType dataType, [SqlText(SqlTextKind.Function)] string functionName, ParametersNullabilityType parametersNullability, params ISqlExpression[] parameters)
		{
			return new SqlFunction(dataType, functionName, parametersNullability, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static SqlSearchCondition SearchCondition(this ISqlExpressionFactory factory, bool isOr = false)
		{
			return new SqlSearchCondition(isOr);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression NonPureFunction(this ISqlExpressionFactory factory, DbDataType dataType, [SqlText(SqlTextKind.Function)] string functionName, params ISqlExpression[] parameters)
		{
			return new SqlFunction(dataType, functionName, SqlFlags.None, parameters);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Null(this ISqlExpressionFactory factory, DbDataType dataType)
		{
			return new SqlValue(dataType, null);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Value<T>(this ISqlExpressionFactory factory, DbDataType dataType, T value)
		{
			return new SqlValue(dataType, value);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Value<T>(this ISqlExpressionFactory factory, T value)
		{
			return factory.Value(factory.GetDbDataType(typeof(T)), value);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression NullValue(this ISqlExpressionFactory factory, DbDataType dataType)
		{
			return new SqlValue(dataType, null);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression NotNull(this ISqlExpressionFactory factory, ISqlExpression expression)
		{
			return new SqlNullabilityExpression(expression, false);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Cast(this ISqlExpressionFactory factory, ISqlExpression expression, DbDataType toDbDataType, bool isMandatory = false)
		{
			return new SqlCastExpression(expression, toDbDataType, null, isMandatory);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Cast(this ISqlExpressionFactory factory, ISqlExpression expression, DbDataType toDbDataType, SqlDataType? fromType, bool isMandatory = false)
		{
			return new SqlCastExpression(expression, toDbDataType, fromType, isMandatory);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Div(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, ISqlExpression y)
		{
			return new SqlBinaryExpression(dbDataType, x, "/", y, Precedence.Multiplicative);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Div<T>(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, T value)
			where T : struct
		{
			return factory.Div(dbDataType, x, factory.Value(dbDataType, value));
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Multiply(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, ISqlExpression y)
		{
			return new SqlBinaryExpression(dbDataType, x, "*", y, Precedence.Multiplicative);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Multiply<T>(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, T value)
			where T : struct
		{
			return factory.Multiply(dbDataType, x, factory.Value(dbDataType, value));
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Multiply<T>(this ISqlExpressionFactory factory, ISqlExpression x, T value)
			where T : struct
		{
			var dbDataType = factory.GetDbDataType(x);
			return factory.Multiply(dbDataType, x, factory.Value(dbDataType, value));
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression BitNot(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression v)
		{
			return new SqlUnaryExpression(dbDataType, v, SqlUnaryOperation.BitwiseNegation, Precedence.Bitwise);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Negate(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression v)
		{
			return new SqlUnaryExpression(dbDataType, v, SqlUnaryOperation.Negation, Precedence.Unary);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression BitAnd(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, ISqlExpression y)
		{
			return new SqlBinaryExpression(dbDataType, x, "&", y, precedence: Precedence.Bitwise);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Sub(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, ISqlExpression y)
		{
			return new SqlBinaryExpression(dbDataType, x, "-", y, Precedence.Subtraction);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Add(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, ISqlExpression y)
		{
			if (dbDataType.SystemType == typeof(string))
				throw new InvalidOperationException("String concatenation must use factory.Concat(...) so it produces SqlConcatExpression. factory.Add is for numeric / temporal arithmetic only.");

			return new SqlBinaryExpression(dbDataType, x, "+", y, Precedence.Additive);
		}

		public static ISqlExpression Binary(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, [SqlText(SqlTextKind.Operator)] string operation, ISqlExpression y)
		{
			return factory.Binary(dbDataType, x, operation, y, Precedence.Additive);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Binary(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, [SqlText(SqlTextKind.Operator)] string operation, ISqlExpression y, int precedence)
		{
			if (dbDataType.SystemType == typeof(string) && (string.Equals(operation, "+", StringComparison.Ordinal) || string.Equals(operation, "||", StringComparison.Ordinal)))
				throw new InvalidOperationException("String concatenation must use factory.Concat(...) so it produces SqlConcatExpression. factory.Binary is for non-concat operations.");

			return new SqlBinaryExpression(dbDataType, x, operation, y, precedence);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Concat(this ISqlExpressionFactory factory, ISqlExpression x, ISqlExpression y)
		{
			return new SqlConcatExpression(true, x, y);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Concat(this ISqlExpressionFactory factory, params ISqlExpression[] expressions)
		{
			if (expressions.Length == 0)
				throw new InvalidOperationException("At least one expression must be provided for concatenation.");

			return new SqlConcatExpression(true, expressions);
		}

		/// <summary>
		/// Builds a <see cref="SqlConcatExpression"/> with the specified <paramref name="preserveNull"/>
		/// semantic — <see langword="true"/> for strict any-null-→-null (e.g. <c>Sql.Concat</c>);
		/// <see langword="false"/> for null-as-empty (each operand wrapped in <c>Coalesce(.., '')</c>
		/// at the lowering layer; <c>string.Concat</c>).
		/// </summary>
		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Concat(this ISqlExpressionFactory factory, bool preserveNull, params ISqlExpression[] expressions)
		{
			if (expressions.Length == 0)
				throw new InvalidOperationException("At least one expression must be provided for concatenation.");

			return new SqlConcatExpression(preserveNull, expressions);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Coalesce(this ISqlExpressionFactory factory, params ISqlExpression[] expressions)
		{
			if (expressions.Length == 0)
				throw new InvalidOperationException("At least one expression must be provided for coalesce.");

			return new SqlCoalesceExpression(expressions);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Condition(this ISqlExpressionFactory factory, ISqlPredicate condition, ISqlExpression trueExpression, ISqlExpression falseExpression)
		{
			return new SqlConditionExpression(condition, trueExpression, falseExpression);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Concat(this ISqlExpressionFactory factory, ISqlExpression x, string value)
		{
			var dbDataType = factory.GetDbDataType(x);
			return factory.Concat(x, factory.Value(dbDataType, value));
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Increment<T>(this ISqlExpressionFactory factory, ISqlExpression x, T value)
			where T : struct
		{
			var dbDataType = factory.GetDbDataType(x);
			return factory.Add(dbDataType, x, factory.Value(dbDataType, value));
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Increment(this ISqlExpressionFactory factory, ISqlExpression x)
		{
			return factory.Increment(x, 1);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Decrement<T>(this ISqlExpressionFactory factory, ISqlExpression x, T value)
			where T : struct
		{
			var dbDataType = factory.GetDbDataType(x);
			return factory.Sub(dbDataType, x, factory.Value(dbDataType, value));
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Decrement(this ISqlExpressionFactory factory, ISqlExpression x)
		{
			return factory.Decrement(x, 1);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Mod(this ISqlExpressionFactory factory, DbDataType dbDataType, ISqlExpression x, ISqlExpression value)
		{
			return new SqlBinaryExpression(dbDataType, x, "%", value, Precedence.Multiplicative);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Mod(this ISqlExpressionFactory factory, ISqlExpression x, ISqlExpression value)
		{
			return factory.Mod(factory.GetDbDataType(x), x, value);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Mod<T>(this ISqlExpressionFactory factory, ISqlExpression x, T value)
			where T : struct
		{
			var dbDataType = factory.GetDbDataType(x);
			return factory.Mod(x, new SqlValue(dbDataType, value));
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression TypeExpression(this ISqlExpressionFactory factory, DbDataType dbDataType)
		{
			return new SqlDataType(dbDataType);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression EnsureType(this ISqlExpressionFactory factory, ISqlExpression expression, DbDataType dbDataType)
		{
			var expressionType = factory.GetDbDataType(expression);
			if (expressionType.EqualsDbOnly(dbDataType))
				return expression;

			return factory.Cast(expression, dbDataType);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static SqlDataType SqlDataType(this ISqlExpressionFactory factory, DbDataType type)
		{
			return new SqlDataType(type);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static SqlDataType SqlDataType(this ISqlExpressionFactory factory, DataType dataType)
		{
			return new SqlDataType(dataType);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlExpression Function(this ISqlExpressionFactory factory, DbDataType dataType, [SqlText(SqlTextKind.Function)] string functionName,
			SqlFunctionArgument[] arguments,
			bool[] argumentsNullability,
			bool? canBeNull = null,
			bool canBeNullInAggregationQuery = true,
			IEnumerable<SqlWindowOrderItem>? withinGroup = null,
			IEnumerable<ISqlExpression>? partitionBy = null,
			IEnumerable<SqlWindowOrderItem>? orderBy = null,
			SqlFrameClause? frameClause = null,
			SqlSearchCondition? filter = null,
			bool isAggregate = false,
			bool canBeAffectedByOrderBy = false,
			SqlKeepClause? keepClause = null,
			Sql.Nulls nullTreatment = Sql.Nulls.None,
			Sql.From fromPosition = Sql.From.None,
			bool isWindowFunction = false,
			SqlArgumentDomain argumentDomain = SqlArgumentDomain.None
		)
		{
			return new SqlExtendedFunction(dataType, functionName, arguments, argumentsNullability,
				canBeNull: canBeNull,
				canBeNullInAggregationQuery: canBeNullInAggregationQuery,
				withinGroup: withinGroup,
				partitionBy: partitionBy,
				orderBy: orderBy,
				filter: filter,
				frameClause: frameClause,
				isAggregate: isAggregate,
				canBeAffectedByOrderBy: canBeAffectedByOrderBy,
				keepClause: keepClause,
				nullTreatment: nullTreatment,
				fromPosition: fromPosition,
				isWindowFunction: isWindowFunction,
				argumentDomain: argumentDomain);
		}

		#region String functions

		public static ISqlExpression ToLower(this ISqlExpressionFactory factory, ISqlExpression expression)
		{
			return factory.Function(factory.GetDbDataType(expression), PseudoFunctions.TO_LOWER, expression);
		}

		public static ISqlExpression ToUpper(this ISqlExpressionFactory factory, ISqlExpression expression)
		{
			return factory.Function(factory.GetDbDataType(expression), PseudoFunctions.TO_UPPER, expression);
		}

		public static ISqlExpression Length(this ISqlExpressionFactory factory, ISqlExpression expression)
		{
			return factory.Function(factory.GetDbDataType(typeof(int)), PseudoFunctions.LENGTH, expression);
		}

		public static ISqlExpression Replace(this ISqlExpressionFactory factory, ISqlExpression expression, ISqlExpression oldSubString, ISqlExpression newSubstring)
		{
			var valueType = factory.GetDbDataType(expression);
			return factory.Function(valueType, PseudoFunctions.REPLACE, expression, EnsureReplaceArgumentType(factory, oldSubString, valueType), EnsureReplaceArgumentType(factory, newSubstring, valueType));
		}

		// An argument is brought to the value's type only when the cast changes nothing it holds: not when it is Unicode
		// beside a non-Unicode value, which loses every character outside the value's code page; not when the value is
		// shorter than the argument or the argument's length is unknown, which cuts its tail; and not to a fixed-length
		// value, which pads it.
		static ISqlExpression EnsureReplaceArgumentType(ISqlExpressionFactory factory, ISqlExpression argument, DbDataType valueType)
		{
			if (AsNonUnicodeAsciiLiteral(argument, valueType) is { } literal)
				return literal;

			var argumentType = factory.GetDbDataType(argument);

			var losesCharacters = valueType.DataType is DataType.Char or DataType.VarChar or DataType.Text
				&& QueryHelper.IsUnicode(argumentType.DataType);

			var losesTail = valueType.Length != null && (argumentType.Length == null || argumentType.Length > valueType.Length);

			var padsTail = valueType.DataType is DataType.Char or DataType.NChar;

			return losesCharacters || losesTail || padsTail ? argument : factory.EnsureType(argument, valueType);
		}

		// An ASCII-only literal reads the same in every code page, so beside a non-Unicode value it stays non-Unicode: a
		// Unicode one would turn the result Unicode, which SQL Server cuts at 4000 characters instead of 8000.
		internal static SqlValue? AsNonUnicodeAsciiLiteral(ISqlExpression argument, DbDataType valueType)
		{
			if (valueType.DataType is not (DataType.Char or DataType.VarChar or DataType.Text)
				|| argument is not SqlValue { ValueType.DataType: not (DataType.Char or DataType.VarChar or DataType.Text) } literal)
				return null;

			var isAscii = literal.Value switch
			{
				string text => IsAscii(text),
				char   c    => c < 0x80,
				_           => false,
			};

			return isAscii ? new SqlValue(literal.ValueType.WithDataType(DataType.VarChar), literal.Value) : null;

			static bool IsAscii(string text)
			{
				foreach (var c in text)
				{
					if (c >= 0x80)
						return false;
				}

				return true;
			}
		}

		#endregion

		#region Predicates

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate ExprPredicate(this ISqlExpressionFactory factory, ISqlExpression expression)
		{
			return new SqlPredicate.Expr(expression);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate IsNullPredicate(this ISqlExpressionFactory factory, ISqlExpression expression, bool isNot = false)
		{
			return new SqlPredicate.IsNull(expression, isNot);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static SqlPredicate.Like LikePredicate(this ISqlExpressionFactory factory, ISqlExpression value, bool isNot, ISqlExpression template, ISqlExpression? escape = null, [SqlText(SqlTextKind.Function)] string? functionName = null)
		{
			return new SqlPredicate.Like(value, isNot, template, escape, functionName);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate Equal(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2, bool? unknownValue)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.Equal, expr2, unknownValue);
		}

		public static ISqlPredicate Equal(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.Equal, expr2, factory.DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate NotEqual(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2, bool? unknownValue)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.NotEqual, expr2, unknownValue);
		}

		public static ISqlPredicate NotEqual(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.NotEqual, expr2, factory.DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null);
		}

		/// <summary>
		/// An ordering comparison, saying what an operand that is absent makes of it.
		/// </summary>
		/// <param name="unknownValue">
		/// What the comparison answers when an operand is absent and the answer has to be one of the two - or
		/// <see langword="null"/> to leave it the third thing SQL has, which a <c>WHERE</c> reads as no and a value
		/// position keeps as absent.
		/// </param>
		/// <remarks>
		/// There is no reading that suits every caller, which is why this is asked for rather than assumed. A
		/// comparison written as a filter wants the language's reading - a value that is not there is neither above
		/// nor below anything, so <see langword="false"/>. A comparison written as the test of a
		/// <see cref="Condition(ISqlExpressionFactory, ISqlPredicate, ISqlExpression, ISqlExpression)"/> often wants
		/// the opposite, because <c>CASE</c> reads the third answer as no and would hand back the other branch's
		/// value where the absence should have carried through; <see langword="true"/> steers it to the branch that
		/// carries it.
		/// <para>
		/// The overload without this parameter picks the second reading for <c>&gt;=</c> and <c>&lt;=</c> and the
		/// first for <c>&gt;</c> and <c>&lt;</c>. That is worth knowing before using it as a filter: taken as a
		/// filter, the second reading lets a row whose value is absent through.
		/// </para>
		/// </remarks>
		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate Greater(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2, bool? unknownValue)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.Greater, expr2, unknownValue);
		}

		/// <inheritdoc cref="Greater(ISqlExpressionFactory, ISqlExpression, ISqlExpression, bool?)"/>
		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate GreaterOrEqual(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2, bool? unknownValue)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.GreaterOrEqual, expr2, unknownValue);
		}

		/// <inheritdoc cref="Greater(ISqlExpressionFactory, ISqlExpression, ISqlExpression, bool?)"/>
		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate Less(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2, bool? unknownValue)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.Less, expr2, unknownValue);
		}

		/// <inheritdoc cref="Greater(ISqlExpressionFactory, ISqlExpression, ISqlExpression, bool?)"/>
		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate LessOrEqual(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2, bool? unknownValue)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.LessOrEqual, expr2, unknownValue);
		}

		public static ISqlPredicate Greater(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.Greater, expr2, factory.DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null);
		}

		public static ISqlPredicate GreaterOrEqual(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.GreaterOrEqual, expr2, factory.DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? true : null);
		}

		public static ISqlPredicate Less(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.Less, expr2, factory.DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null);
		}

		public static ISqlPredicate LessOrEqual(this ISqlExpressionFactory factory, ISqlExpression expr1, ISqlExpression expr2)
		{
			return new SqlPredicate.ExprExpr(expr1, SqlPredicate.Operator.LessOrEqual, expr2, factory.DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? true : null);
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "factory is an extension point")]
		public static ISqlPredicate IsNull(this ISqlExpressionFactory factory, ISqlExpression expr, bool isNot = false)
		{
			return new SqlPredicate.IsNull(expr, isNot);
		}

		#endregion
	}
}
