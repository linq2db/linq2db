using System;
using System.Linq.Expressions;

using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Linq.Translation
{
	public interface ITranslationContext : ISqlExpressionTranslator
	{
		[Flags]
		public enum AllowedAggregationOperators
		{
			None     = 0,
			Filter   = 1 << 0,
			OrderBy  = 1 << 1,
			Distinct = 1 << 2,

			All = Filter | OrderBy | Distinct,
		}

		public record OrderByInformation(Expression Expr, bool IsDescending, Sql.NullsPosition Nulls);

		Expression Translate(Expression expression, TranslationFlags translationFlags = TranslationFlags.Sql);

		MappingSchema            MappingSchema { get; }
		DataOptions              DataOptions   { get; }

		/// <summary>Read-only, translation-relevant subset of the provider's SQL flags (see <see cref="TranslationProviderFlags"/>).</summary>
		TranslationProviderFlags ProviderFlags { get; }

		ISqlExpressionFactory ExpressionFactory { get; }

		ColumnDescriptor? CurrentColumnDescriptor { get; }
		SelectQuery       CurrentSelectQuery      { get; }
		string?           CurrentAlias            { get; }

		SqlPlaceholderExpression CreatePlaceholder(SelectQuery    selectQuery, ISqlExpression sqlExpression,  Expression basedOn);
		SqlErrorExpression       CreateErrorExpression(Expression basedOn,     string?        message = null, Type?      type = null);

		Expression? GetAggregationContext(Expression     expression);
		SelectQuery GetAggregationSelectQuery(Expression enumerableContext);

		bool CanBeEvaluatedOnClient(Expression expression);

		bool    CanBeEvaluated(Expression     expression);
		object? Evaluate(Expression           expression);
		bool    TryEvaluate(ISqlExpression    expression, out object? result);

		Expression? BuildArrayAggregationFunction(
			int                                                       sequenceExpressionIndex,
			Expression                                                functionExpression,
			AllowedAggregationOperators                               allowedOperations,
			Func<IAggregationContext, BuildAggregationFunctionResult> functionFactory
		);

		Expression? BuildAggregationFunction(
			int                                                       sequenceExpressionIndex,
			Expression                                                functionExpression,
			AllowedAggregationOperators                               allowedOperations,
			Func<IAggregationContext, BuildAggregationFunctionResult> functionFactory
		);

		/// <summary>
		/// Forces expression cache to compare expressions by value, not by reference.
		/// </summary>
		/// <param name="expression"></param>
		void MarkAsNonParameter(Expression expression, object? currentValue);

		/// <summary>
		/// Forces expression cache to compare <paramref name="expression"/> by value, where <paramref name="expression"/> is
		/// computed from the query expression node <paramref name="source"/> and is not itself part of the query expression.
		/// </summary>
		/// <param name="expression">Expression evaluated on cache lookup and compared with <paramref name="currentValue"/>.</param>
		/// <param name="currentValue">Value of <paramref name="expression"/> the query was built with.</param>
		/// <param name="source">Query expression node <paramref name="expression"/> is computed from.</param>
		void MarkAsNonParameter(Expression expression, object? currentValue, Expression source);

		IDisposable UsingColumnDescriptor(ColumnDescriptor? columnDescriptor);

		/// <summary>
		/// Types what is translated within the returned scope as the operands of a comparison between <paramref name="left"/>
		/// and <paramref name="right"/> are typed: a value written beside a column takes the form that column stores.
		/// </summary>
		/// <param name="left">The left operand of the comparison.</param>
		/// <param name="right">The right operand of the comparison.</param>
		/// <returns>The scope; disposing it restores the previous typing.</returns>
		IDisposable UsingComparisonDescriptor(Expression left, Expression right);

		IDisposable UsingCurrentAggregationContext(Expression basedOn);
	}
}
